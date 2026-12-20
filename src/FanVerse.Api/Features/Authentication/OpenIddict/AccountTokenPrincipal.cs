using System.Security.Claims;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace FanVerse.Api.Features.Authentication.OpenIddict;

internal static class AccountTokenPrincipal
{
    internal const string SecurityStamp = "fanverse_security_stamp";
    internal const string ClientClaim = "fanverse_client_id";
    internal const string ChannelClaim = "fanverse_auth_channel";
    internal const string Web = "web";
    internal const string Mobile = "mobile";

    internal static ClaimsPrincipal Create(Guid userId, string stamp, string clientId, string channel,
        IEnumerable<string> scopes)
    {
        var identity = new ClaimsIdentity(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        identity.SetClaim(Claims.Subject, userId.ToString());
        identity.SetClaim(SecurityStamp, stamp);
        identity.SetClaim(ClientClaim, clientId);
        identity.SetClaim(ChannelClaim, channel);
        identity.SetDestinations(claim => claim.Type is ClientClaim or ChannelClaim
            ? [Destinations.AccessToken]
            : []);
        var principal = new ClaimsPrincipal(identity);
        principal.SetScopes(scopes);
        principal.SetResources("fanverse-api");
        return principal;
    }

    internal static bool IsMobile(ClaimsPrincipal? principal) =>
        principal?.GetClaim(ChannelClaim) == Mobile;
}
