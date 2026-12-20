using FanVerse.Infrastructure.Features.Authentication.OpenIddict.Sessions;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace FanVerse.Api.Features.Authentication.OpenIddict.Sessions;

internal sealed class SessionRevocation(
    IOpenIddictTokenManager tokens,
    RefreshTokenStore refreshTokens,
    OpenIddictServerHandlers.Protection.ValidateTokenEntry defaultTokenEntryValidation,
    ILogger<SessionRevocation> logger)
    : IOpenIddictServerHandler<ValidateTokenContext>, IOpenIddictServerHandler<HandleRevocationRequestContext>
{
    public async ValueTask HandleAsync(ValidateTokenContext context)
    {
        if (context.EndpointType != OpenIddictServerEndpointType.Revocation)
        {
            await defaultTokenEntryValidation.HandleAsync(context);
            return;
        }

        // Revocation can accept a rotated refresh token without triggering replay handling
        // before the revocation request's client and permissions have been validated.
        try
        {
            var token = await tokens.FindByIdAsync(context.TokenId!, context.CancellationToken);
            var status = token is null ? null : await tokens.GetStatusAsync(token, context.CancellationToken);
            var redeemedRefreshToken = status == Statuses.Redeemed &&
                context.Principal?.HasTokenType(TokenTypeIdentifiers.RefreshToken) == true;
            if (status != Statuses.Valid && !redeemedRefreshToken)
            {
                context.Reject(Errors.InvalidToken);
            }
        }
        catch (Exception exception) when (!context.CancellationToken.IsCancellationRequested)
        {
            logger.LogError("Revocation token status could not be checked. Failure type: {FailureType}.", exception.GetType().Name);
            context.Reject(Errors.ServerError);
        }
    }

    public async ValueTask HandleAsync(HandleRevocationRequestContext context)
    {
        var principal = context.GenericTokenPrincipal;
        if (context.Request.ClientId is not { Length: > 0 } clientId ||
            principal?.GetTokenId() is not { Length: > 0 } ||
            principal.GetAuthorizationId() is not { Length: > 0 } authorizationId ||
            !principal.GetPresenters().Contains(clientId, StringComparer.Ordinal))
        {
            context.Reject(Errors.InvalidToken);
            return;
        }

        try
        {
            if (!await refreshTokens.RevokeAuthorizationAsync(authorizationId, context.CancellationToken))
            {
                context.Reject(Errors.InvalidToken);
            }
        }
        catch (Exception exception) when (!context.CancellationToken.IsCancellationRequested)
        {
            logger.LogError("Session revocation could not be confirmed. Failure type: {FailureType}.", exception.GetType().Name);
            context.Reject(Errors.ServerError);
        }
    }
}
