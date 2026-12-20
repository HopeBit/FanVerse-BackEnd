using FanVerse.Api.Features.Authentication.Mobile.SignIn;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Features.Authentication.Mobile.Sessions;
using Microsoft.AspNetCore.Identity;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace FanVerse.Api.Features.Authentication.OpenIddict;

internal sealed class ValidateGrantAccount(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    MobileAccountCredentials mobileAccounts,
    ILogger<ValidateGrantAccount> logger) : IOpenIddictServerHandler<HandleTokenRequestContext>
{
    public async ValueTask HandleAsync(HandleTokenRequestContext context)
    {
        if (!context.Request.IsRefreshTokenGrantType() && !context.Request.IsAuthorizationCodeGrantType())
        {
            return;
        }

        var principal = context.Request.IsAuthorizationCodeGrantType()
            ? context.AuthorizationCodePrincipal
            : context.RefreshTokenPrincipal;
        var subject = principal?.GetClaim(Claims.Subject);
        var stamp = principal?.GetClaim(AccountTokenPrincipal.SecurityStamp);
        var user = Guid.TryParse(subject, out var userId)
            ? await userManager.FindByIdAsync(userId.ToString())
            : null;

        if (user is null || string.IsNullOrEmpty(principal?.GetAuthorizationId()) || string.IsNullOrEmpty(stamp) ||
            !await signInManager.CanSignInAsync(user) ||
            await userManager.IsLockedOutAsync(user) ||
            (context.Request.ClientId == MobileLoginGrant.ClientId && !AccountTokenPrincipal.IsMobile(principal)) ||
            (AccountTokenPrincipal.IsMobile(principal) && !await mobileAccounts.IsEligibleAsync(user, context.CancellationToken)) ||
            !string.Equals(stamp, await userManager.GetSecurityStampAsync(user), StringComparison.Ordinal))
        {
            logger.LogInformation("Token exchange rejected by account eligibility checks. Grant type: {GrantType}.",
                context.Request.GrantType);
            context.Reject(Errors.InvalidGrant);
        }
    }
}
