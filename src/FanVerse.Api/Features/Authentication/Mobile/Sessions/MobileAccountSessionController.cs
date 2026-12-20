using System.Globalization;
using Asp.Versioning;
using FanVerse.Application.Features.Authentication.Mobile.Sessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using OpenIddict.Abstractions;

namespace FanVerse.Api.Features.Authentication.Mobile.Sessions;

[ApiController]
[ApiVersion(1.0)]
[Route("v{version:apiVersion}/auth/sessions/revoke-all")]
[Authorize(AuthenticationSchemes = MobileSessionAuthentication.SchemeName)]
[RequireHttps]
[Consumes("application/json")]
[RequestSizeLimit(8192)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MobileAccountSessionController(
    IMobileSessionStore sessions,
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

        if (!Guid.TryParse(User.GetClaim(OpenIddictConstants.Claims.Subject), out var userId) ||
            MobileCredential.Digest(MobileSessionAuthentication.ReadBearer(Request), MobileCredentialKind.Access) is not { } digest)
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
            return await sessions.RevokeAllAsync(userId, digest, password, cancellationToken)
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
