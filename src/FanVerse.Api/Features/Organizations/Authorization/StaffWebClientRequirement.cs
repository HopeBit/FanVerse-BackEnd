using FanVerse.Api.Features.Authentication.Mobile.SignIn;
using FanVerse.Api.Features.Authentication.OpenIddict;
using Microsoft.AspNetCore.Authorization;
using OpenIddict.Abstractions;

namespace FanVerse.Api.Features.Organizations.Authorization;

internal sealed class StaffWebClientRequirement : IAuthorizationRequirement;

internal sealed class StaffWebClientHandler(IConfiguration configuration)
    : AuthorizationHandler<StaffWebClientRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, StaffWebClientRequirement requirement)
    {
        var allowedClients = configuration.GetSection("Auth:WebClientIds").Get<string[]>() ?? [];
        if (context.User.GetClaim(AccountTokenPrincipal.ChannelClaim) == AccountTokenPrincipal.Web &&
            context.User.GetClaim(AccountTokenPrincipal.ClientClaim) is { Length: > 0 } clientId &&
            clientId != MobileLoginGrant.ClientId &&
            allowedClients.Contains(clientId, StringComparer.Ordinal))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
