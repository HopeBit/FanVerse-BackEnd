using FanVerse.Api.Features.Authentication.OpenIddict;
using FanVerse.Infrastructure.Features.Authentication.Mobile.Sessions;
using OpenIddict.Abstractions;
using OpenIddict.Validation;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Validation.OpenIddictValidationEvents;

namespace FanVerse.Api.Features.Authentication.Mobile.SignIn;

internal sealed class ValidateMobileAccess(MobileAccountCredentials accounts)
    : IOpenIddictValidationHandler<ValidateTokenContext>
{
    public async ValueTask HandleAsync(ValidateTokenContext context)
    {
        var mobileClient = context.Principal?.GetClaim(AccountTokenPrincipal.ClientClaim) == MobileLoginGrant.ClientId;
        if ((mobileClient || AccountTokenPrincipal.IsMobile(context.Principal)) &&
            (!mobileClient || !AccountTokenPrincipal.IsMobile(context.Principal) ||
                context.Principal is null ||
                !Guid.TryParse(context.Principal.GetClaim(Claims.Subject), out var userId) ||
                !await accounts.CanAccessAsync(userId, context.CancellationToken)))
        {
            context.Reject(Errors.InvalidToken);
        }
    }
}
