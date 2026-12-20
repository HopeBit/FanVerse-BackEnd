using System.Globalization;
using FanVerse.Api.Features.Authentication.Mobile.Sessions;
using FanVerse.Api.Features.Authentication.OpenIddict;
using FanVerse.Infrastructure.Features.Authentication.AccountSessions;
using FanVerse.Infrastructure.Features.Authentication.Mobile.Sessions;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Identity;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace FanVerse.Api.Features.Authentication.Mobile.SignIn;

internal sealed class MobileLoginGrant(
    MobileAccountCredentials accounts,
    AccountSessionStore sessions,
    MobileLoginRateLimiter limits,
    ILookupNormalizer normalizer,
    IOpenIddictApplicationManager applications,
    IOpenIddictAuthorizationManager authorizations,
    ILogger<MobileLoginGrant> logger) : IOpenIddictServerHandler<HandleTokenRequestContext>
{
    internal const string GrantType = "urn:fanverse:grant-type:mobile-login";
    internal const string ClientId = "fanverse-mobile";
    internal const string EnableSetting = "Auth:Mobile:OpenIddictEnabled";

    public async ValueTask HandleAsync(HandleTokenRequestContext context)
    {
        if (context.Request.GrantType != GrantType)
        {
            return;
        }

        if (context.Request.ClientId != ClientId)
        {
            logger.LogWarning("Mobile grant requested by a disallowed client.");
            context.Reject(Errors.UnauthorizedClient);
            return;
        }

        var http = context.Transaction.GetHttpRequest()!;
        var scopes = context.Request.GetScopes();
        if (scopes.Any(scope => scope != Scopes.OfflineAccess))
        {
            context.Reject(Errors.InvalidScope);
            return;
        }

        var form = http.Form;
        if (http.Query.Count != 0 || form.Any(field => field.Value.Count != 1) ||
            form.Keys.Any(key => key is not ("client_id" or "grant_type" or "email" or "password" or "scope")) ||
            AccountAuthInput.ReadEmail(form["email"].FirstOrDefault()) is not { } email ||
            form["password"].FirstOrDefault() is not { Length: > 0 and <= 1024 } password)
        {
            context.Reject(Errors.InvalidRequest);
            return;
        }

        var address = http.HttpContext.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown";
        if (!limits.TryAcquire(normalizer.NormalizeEmail(email)!, address, out var retry))
        {
            logger.LogWarning("Mobile grant rate limit reached.");
            var response = http.HttpContext.Response;
            response.StatusCode = StatusCodes.Status429TooManyRequests;
            response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retry.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            response.Headers.CacheControl = "no-store";
            response.Headers.Pragma = "no-cache";
            await response.WriteAsJsonAsync(new { error = "temporarily_unavailable" }, context.CancellationToken);
            context.HandleRequest();
            return;
        }

        try
        {
            var application = await applications.FindByClientIdAsync(ClientId, context.CancellationToken);
            if (application is null || !await applications.HasClientTypeAsync(application, ClientTypes.Public, context.CancellationToken) ||
                !await applications.HasApplicationTypeAsync(application, ApplicationTypes.Native, context.CancellationToken))
            {
                context.Reject(Errors.UnauthorizedClient);
                return;
            }

            var credentials = await accounts.VerifyAsync(email, password, context.CancellationToken);
            if (credentials is not { } account)
            {
                logger.LogWarning("Mobile grant rejected by credential or account eligibility checks.");
                context.Reject(Errors.InvalidGrant, "Invalid email or password.");
                return;
            }

            var principal = AccountTokenPrincipal.Create(account.UserId, account.SecurityStamp, ClientId,
                AccountTokenPrincipal.Mobile, scopes);
            var applicationId = await applications.GetIdAsync(application, context.CancellationToken);
            if (applicationId is null || !await sessions.CreateAuthorizationAsync(account.UserId, account.SecurityStamp,
                async () =>
                {
                    var authorization = await authorizations.CreateAsync(principal, account.UserId.ToString(), applicationId,
                        AuthorizationTypes.AdHoc, scopes, context.CancellationToken);
                    principal.SetAuthorizationId(await authorizations.GetIdAsync(authorization, context.CancellationToken));
                }, context.CancellationToken, requireMobileEligibility: true))
            {
                context.Reject(Errors.InvalidGrant, "Invalid email or password.");
                return;
            }

            context.SignIn(principal);
        }
        catch (Exception exception) when (MobileSessionAuthentication.IsStoreFailure(exception))
        {
            logger.LogWarning("Mobile grant processing unavailable. Failure type: {FailureType}.", exception.GetType().Name);
            context.Reject(Errors.ServerError);
        }
    }
}
