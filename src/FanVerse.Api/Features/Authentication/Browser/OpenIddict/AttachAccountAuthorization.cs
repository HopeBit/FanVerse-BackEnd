using FanVerse.Api.Features.Authentication.OpenIddict;
using FanVerse.Infrastructure.Features.Authentication.AccountSessions;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace FanVerse.Api.Features.Authentication.Browser.OpenIddict;

internal sealed class AttachAccountAuthorization(
    AccountSessionStore sessions,
    OpenIddictServerHandlers.AttachAuthorization attachAuthorization) : IOpenIddictServerHandler<ProcessSignInContext>
{
    public async ValueTask HandleAsync(ProcessSignInContext context)
    {
        if (context.EndpointType != OpenIddictServerEndpointType.Authorization || !context.GenerateAuthorizationCode)
        {
            await attachAuthorization.HandleAsync(context);
            return;
        }

        var stamp = context.Principal?.GetClaim(AccountTokenPrincipal.SecurityStamp);
        if (string.IsNullOrEmpty(stamp) || !Guid.TryParse(context.Principal?.GetClaim(Claims.Subject), out var userId) ||
            !await sessions.CreateAuthorizationAsync(userId, stamp,
                () => attachAuthorization.HandleAsync(context), context.CancellationToken))
        {
            context.Reject(Errors.AccessDenied);
        }
    }
}
