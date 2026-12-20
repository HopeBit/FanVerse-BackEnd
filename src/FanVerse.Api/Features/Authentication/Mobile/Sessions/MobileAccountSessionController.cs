using System.Globalization;
using Asp.Versioning;
using FanVerse.Api.Features.Authentication.Mobile.SignIn;
using FanVerse.Api.Features.Authentication.OpenIddict;
using FanVerse.Application.Features.Authentication.Mobile.Sessions;
using FanVerse.Infrastructure.Features.Authentication.AccountSessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using OpenIddict.Abstractions;

namespace FanVerse.Api.Features.Authentication.Mobile.Sessions;

[ApiController]
[ApiVersion(1.0)]
[Route("v{version:apiVersion}/auth/sessions/revoke-all")]
[Authorize(Policy = MobileSessionAuthentication.ProfilePolicy)]
[RequireHttps]
[Consumes("application/json")]
[RequestSizeLimit(8192)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MobileAccountSessionController(
    IMobileSessionStore sessions,
    AccountSessionStore accountSessions,
    MobileLoginRateLimiter limits,
    ILookupNormalizer normalizer,
    ILogger<MobileAccountSessionController> logger) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting(MobileAuthServiceCollectionExtensions.LoginIpPolicy)]
    public async Task<IActionResult> RevokeAllAsync(MobileRevokeAllRequest request, CancellationToken cancellationToken)
    {
        if (request.Password is not { Length: > 0 and <= 1024 } password)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "A password is required.");
        }

        var digest = MobileCredential.Digest(MobileSessionAuthentication.ReadBearer(Request), MobileCredentialKind.Access);
        var mobileGrant = AccountTokenPrincipal.IsMobile(User) &&
            User.GetClaim(AccountTokenPrincipal.ClientClaim) == MobileLoginGrant.ClientId;
        var authorizationId = User.GetAuthorizationId();
        if (!Guid.TryParse(User.GetClaim(OpenIddictConstants.Claims.Subject), out var userId) ||
            (mobileGrant ? string.IsNullOrEmpty(authorizationId) : digest is null))
        {
            return Unauthorized();
        }

        if (!limits.TryAcquire(normalizer.NormalizeEmail(userId.ToString())!, out var retry))
        {
            Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retry.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            return Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Too many confirmation attempts.");
        }

        try
        {
            var revoked = mobileGrant
                ? await accountSessions.RevokeAllOpenIddictAsync(userId, authorizationId!, MobileLoginGrant.ClientId, password, cancellationToken)
                : await sessions.RevokeAllAsync(userId, digest!, password, cancellationToken);
            return revoked
                ? NoContent()
                : Problem(statusCode: StatusCodes.Status403Forbidden, title: "Current password confirmation failed.");
        }
        catch (Exception exception) when (MobileSessionAuthentication.IsStoreFailure(exception))
        {
            logger.LogWarning("Account-wide logout could not be confirmed. Failure type: {FailureType}.", exception.GetType().Name);
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Account-wide logout could not be confirmed.");
        }
    }
}

public sealed record MobileRevokeAllRequest(string? Password);
