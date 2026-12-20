using System.Globalization;
using Asp.Versioning;
using FanVerse.Application.Features.Authentication.Mobile.Sessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace FanVerse.Api.Features.Authentication.Mobile.Sessions;

[ApiController]
[ApiVersion(1.0)]
[Route("v{version:apiVersion}/auth/sessions")]
[AllowAnonymous]
[RequireHttps]
[Consumes("application/json")]
[RequestSizeLimit(8192)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MobileSessionController(
    IMobileSessionStore sessions,
    IOptionsMonitor<MobileAuthOptions> options,
    MobileLoginRateLimiter limits,
    ILookupNormalizer normalizer,
    ILogger<MobileSessionController> logger) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting(MobileAuthServiceCollectionExtensions.LoginIpPolicy)]
    [ProducesResponseType(typeof(MobileSessionCredentials), StatusCodes.Status201Created)]
    public async Task<IActionResult> SignInAsync(MobileSignInRequest request, CancellationToken cancellationToken)
    {
        if (!options.CurrentValue.IssuanceEnabled)
        {
            return NotFound();
        }

        if (AccountAuthInput.ReadEmail(request.Email) is not { } email ||
            request.Password is not { Length: > 0 and <= 1024 } password)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid sign-in request.");
        }

        if (!limits.TryAcquire(normalizer.NormalizeEmail(email)!, out var retry))
        {
            Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retry.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            return Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Too many sign-in requests.");
        }

        try
        {
            var credentials = await sessions.SignInAsync(email, password, cancellationToken);
            return credentials is null
                ? Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid email or password.")
                : StatusCode(StatusCodes.Status201Created, credentials);
        }
        catch (Exception exception) when (MobileSessionAuthentication.IsStoreFailure(exception))
        {
            logger.LogWarning("Mobile sign-in unavailable. Failure type: {FailureType}.", exception.GetType().Name);
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Sign-in is temporarily unavailable.");
        }
    }

    [HttpPost("refresh")]
    [EnableRateLimiting(MobileAuthServiceCollectionExtensions.RefreshIpPolicy)]
    [ProducesResponseType(typeof(MobileSessionCredentials), StatusCodes.Status200OK)]
    public async Task<IActionResult> RefreshAsync(MobileRefreshRequest request, CancellationToken cancellationToken)
    {
        if (!options.CurrentValue.ValidationEnabled)
        {
            return NotFound();
        }

        if (MobileCredential.Digest(request.RefreshToken, MobileCredentialKind.Refresh) is not { } digest)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid refresh request.");
        }

        try
        {
            var credentials = await sessions.RefreshAsync(digest, cancellationToken);
            return credentials is null
                ? Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Session is no longer available.")
                : Ok(credentials);
        }
        catch (Exception exception) when (MobileSessionAuthentication.IsStoreFailure(exception))
        {
            logger.LogWarning("Mobile refresh unavailable. Failure type: {FailureType}.", exception.GetType().Name);
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Session refresh is temporarily unavailable.");
        }
    }

    [HttpPost("revoke")]
    [EnableRateLimiting(MobileAuthServiceCollectionExtensions.RevokeIpPolicy)]
    public async Task<IActionResult> RevokeAsync(MobileRefreshRequest request, CancellationToken cancellationToken)
    {
        if (!options.CurrentValue.ValidationEnabled)
        {
            return NotFound();
        }

        if (MobileCredential.Digest(request.RefreshToken, MobileCredentialKind.Refresh) is not { } digest)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid revocation request.");
        }

        try
        {
            await sessions.RevokeAsync(digest, cancellationToken);
            return NoContent();
        }
        catch (Exception exception) when (MobileSessionAuthentication.IsStoreFailure(exception))
        {
            logger.LogWarning("Mobile logout revocation could not be confirmed. Failure type: {FailureType}.", exception.GetType().Name);
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Session revocation could not be confirmed.");
        }
    }
}

public sealed record MobileSignInRequest(string? Email, string? Password);
public sealed record MobileRefreshRequest(string? RefreshToken);
