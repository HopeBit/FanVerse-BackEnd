using System.Security.Claims;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace FanVerse.Api.Features.Authentication.Browser.OpenIddict;

public class AuthorizationController(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IOpenIddictApplicationManager applicationManager) : ControllerBase
{
    [HttpGet("/connect/authorize")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> AuthorizeAsync()
    {
        var request = HttpContext.GetOpenIddictServerRequest();
        if (request is null || string.IsNullOrEmpty(request.ClientId))
        {
            return BadRequest();
        }

        var scheme = OpenIddictServerAspNetCoreDefaults.AuthenticationScheme;
        var requestsOfflineAccess = request.HasScope(Scopes.OfflineAccess);
        if (request.MaxAge is not null || !string.IsNullOrEmpty(request.Prompt))
        {
            return Forbid(scheme);
        }

        var cancellationToken = HttpContext.RequestAborted;
        var application = await applicationManager.FindByClientIdAsync(request.ClientId, cancellationToken);
        if (application is null ||
            !await applicationManager.HasConsentTypeAsync(application, ConsentTypes.Implicit, cancellationToken))
        {
            return Forbid(scheme);
        }

        if (requestsOfflineAccess &&
            !await applicationManager.HasApplicationTypeAsync(application, ApplicationTypes.Native, cancellationToken))
        {
            return Forbid(scheme);
        }

        var session = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        var browserUser = session.Principal;
        if (!session.Succeeded || browserUser is null)
        {
            return Challenge(IdentityConstants.ApplicationScheme);
        }

        var stamp = browserUser.FindFirstValue(userManager.Options.ClaimsIdentity.SecurityStampClaimType);
        var user = await signInManager.ValidateSecurityStampAsync(browserUser);
        if (user is null || string.IsNullOrEmpty(stamp))
        {
            await signInManager.SignOutAsync();
            return Challenge(IdentityConstants.ApplicationScheme);
        }

        if (!await signInManager.CanSignInAsync(user) || await userManager.IsLockedOutAsync(user))
        {
            return Forbid(scheme);
        }

        var identity = new ClaimsIdentity(authenticationType: scheme);
        identity.SetClaim(Claims.Subject, user.Id.ToString());
        identity.SetClaim(ValidateGrantAccount.SecurityStampClaim, stamp);
        var principal = new ClaimsPrincipal(identity);
        if (request.HasScope(Scopes.OpenId))
        {
            principal.SetScopes(Scopes.OpenId);
        }

        if (requestsOfflineAccess)
        {
            principal.SetScopes(principal.GetScopes().Add(Scopes.OfflineAccess));
        }

        principal.SetResources("fanverse-api");
        return SignIn(principal, scheme);
    }
}
