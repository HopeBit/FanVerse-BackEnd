using FanVerse.Application.Features.Organizations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;

namespace FanVerse.Api.Features.Organizations.Authorization;

public sealed record OrganizationPermissionRequirement(OrganizationPermission Permission) : IAuthorizationRequirement;

internal sealed class OrganizationPermissionHandler(
    IHttpContextAccessor request,
    IOrganizationMembershipStore memberships) : AuthorizationHandler<OrganizationPermissionRequirement, Guid>
{
    // The endpoint supplies the owning organization from its scoped resource lookup.
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
        OrganizationPermissionRequirement requirement, Guid owningOrganizationId)
    {
        if (owningOrganizationId == Guid.Empty ||
            OrganizationPermissions.RequiredRole(requirement.Permission) is not { } role ||
            request.HttpContext is not { } http ||
            context.User.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(context.User.GetClaim(OpenIddictConstants.Claims.Subject), out var userId) || userId == Guid.Empty)
        {
            return;
        }

        var authentication = await http.AuthenticateAsync(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        if (authentication.Succeeded &&
            Guid.TryParse(authentication.Principal?.GetClaim(OpenIddictConstants.Claims.Subject), out var webUserId) &&
            userId == webUserId &&
            await memberships.HasActiveRoleAsync(owningOrganizationId, webUserId, role, http.RequestAborted))
        {
            context.Succeed(requirement);
        }
    }
}
