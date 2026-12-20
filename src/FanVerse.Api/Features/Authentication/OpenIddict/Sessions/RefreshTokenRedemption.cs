using FanVerse.Infrastructure.Features.Authentication.OpenIddict.Sessions;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static FanVerse.Infrastructure.Features.Authentication.OpenIddict.Sessions.RefreshTokenStore;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace FanVerse.Api.Features.Authentication.OpenIddict.Sessions;

internal sealed class RefreshTokenRedemption(
    IOpenIddictTokenManager tokens,
    RefreshTokenStore refreshTokens,
    OpenIddictServerHandlers.RedeemTokenEntry defaultRedemption,
    ILogger<RefreshTokenRedemption> logger)
    : IOpenIddictServerHandler<ValidateTokenContext>, IOpenIddictServerHandler<ProcessSignInContext>
{
    public async ValueTask HandleAsync(ValidateTokenContext context)
    {
        if (context.EndpointType != OpenIddictServerEndpointType.Token ||
            context.Request is not { } request || !request.IsRefreshTokenGrantType() ||
            context.Principal is not { } principal || !principal.HasTokenType(TokenTypeIdentifiers.RefreshToken))
        {
            return;
        }

        // Check the presenter before the built-in token entry handler can act on a replay.
        if (string.IsNullOrEmpty(request.ClientId) ||
            !principal.GetPresenters().Contains(request.ClientId, StringComparer.Ordinal) ||
            string.IsNullOrEmpty(context.TokenId))
        {
            context.Reject(Errors.InvalidToken);
            return;
        }

        try
        {
            var token = await tokens.FindByIdAsync(context.TokenId, context.CancellationToken);
            if (token is null)
            {
                context.Reject(Errors.InvalidToken);
            }
            else if (await tokens.HasStatusAsync(token, Statuses.Redeemed, context.CancellationToken))
            {
                await RevokeReplayedGrantAsync(context.AuthorizationId, RedemptionResult.AlreadyRedeemed, context.CancellationToken);
                context.Reject(Errors.InvalidToken);
            }
        }
        catch (Exception exception) when (!context.CancellationToken.IsCancellationRequested)
        {
            logger.LogError("Refresh token status could not be checked. Failure type: {FailureType}.", exception.GetType().Name);
            context.Reject(Errors.ServerError);
        }
    }

    public async ValueTask HandleAsync(ProcessSignInContext context)
    {
        if (context.EndpointType != OpenIddictServerEndpointType.Token ||
            !context.Request.IsRefreshTokenGrantType() || context.Options.DisableRollingRefreshTokens)
        {
            await defaultRedemption.HandleAsync(context);
            return;
        }

        var authentication = context.Transaction.GetProperty<ProcessAuthenticationContext>(typeof(ProcessAuthenticationContext).FullName!);
        var principal = authentication?.RefreshTokenPrincipal;
        if (principal?.GetTokenId() is not { Length: > 0 } tokenId)
        {
            context.Reject(Errors.InvalidGrant);
            return;
        }

        RedemptionResult result;
        try
        {
            result = await refreshTokens.RedeemAsync(tokenId, context.Options.TimeProvider.GetUtcNow(), context.CancellationToken);
        }
        catch (Exception exception) when (!context.CancellationToken.IsCancellationRequested)
        {
            logger.LogError("Refresh token redemption could not be confirmed. Failure type: {FailureType}.", exception.GetType().Name);
            context.Reject(Errors.ServerError);
            return;
        }

        if (result == RedemptionResult.Redeemed)
        {
            return;
        }

        if (result is RedemptionResult.AlreadyRedeemed or RedemptionResult.ConcurrencyConflict)
        {
            await RevokeReplayedGrantAsync(principal.GetAuthorizationId(), result, context.CancellationToken);
        }

        context.Reject(Errors.InvalidGrant);
    }

    private async ValueTask RevokeReplayedGrantAsync(string? authorizationId, RedemptionResult detection, CancellationToken cancellationToken)
    {
        logger.LogWarning("Refresh token reuse detected. Detection: {Detection}.", detection);

        try
        {
            if (authorizationId is not { Length: > 0 } ||
                !await refreshTokens.RevokeAuthorizationAsync(authorizationId, cancellationToken))
            {
                logger.LogError("Refresh token reuse could not be contained because the authorization was unavailable.");
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("Authorization revocation could not be confirmed after refresh token reuse. Failure type: {FailureType}.",
                exception.GetType().Name);
        }
    }
}
