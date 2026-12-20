using Asp.Versioning;
using FanVerse.Api.Features.Authentication.Mobile.Sessions;
using FanVerse.Api.Features.Authentication.PasswordRecovery;
using FanVerse.Api.Features.Authentication.Registration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using PasswordRecoveryService = FanVerse.Api.Features.Authentication.PasswordRecovery.PasswordRecovery;

namespace FanVerse.Api.Features.Authentication.Mobile.Accounts;

[ApiController]
[ApiVersion(1.0)]
[Route("v{version:apiVersion}/auth")]
[AllowAnonymous]
[RequireHttps]
[Consumes("application/json")]
[RequestSizeLimit(8192)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MobileAccountController(
    AccountRegistration registration,
    PasswordRecoveryService recovery,
    IOptionsMonitor<MobileAuthOptions> options,
    IConfiguration configuration,
    ILogger<MobileAccountController> logger) : ControllerBase
{
    private bool RegistrationEnabled => options.CurrentValue.AccountLinksEnabled &&
        configuration.GetValue<bool>("Auth:Registration:Enabled");
    private bool RecoveryEnabled => options.CurrentValue.AccountLinksEnabled &&
        configuration.GetValue<bool>(PasswordRecoveryServiceCollectionExtensions.EnabledSetting);

    [HttpPost("registration/request")]
    [EnableRateLimiting(RegistrationServiceCollectionExtensions.RequestLinkPolicy)]
    public async Task<IActionResult> RequestRegistrationAsync(MobileAccountEmail request, CancellationToken cancellationToken)
    {
        if (!RegistrationEnabled)
        {
            return NotFound();
        }

        if (AccountAuthInput.ReadEmail(request.Email) is not { } address)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Enter a valid email address.");
        }

        try
        {
            await registration.SendVerificationAsync(address, cancellationToken, useMobileLink: true);
            return Accepted();
        }
        catch (RegistrationEmailDeliveryException exception)
        {
            logger.LogWarning("Mobile verification email unavailable. Failure type: {FailureType}.",
                exception.InnerException!.GetType().Name);
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Email delivery is temporarily unavailable.");
        }
    }

    [HttpPost("registration/complete")]
    [EnableRateLimiting(RegistrationServiceCollectionExtensions.CompleteRegistrationPolicy)]
    public async Task<IActionResult> CompleteRegistrationAsync(MobileRegistrationCompletion request)
    {
        if (!RegistrationEnabled)
        {
            return NotFound();
        }

        if (registration.ReadVerifiedAddress(request.Proof) is not { } address)
        {
            return InvalidProof();
        }

        if (request.Password is not { Length: > 0 and <= 128 } password)
        {
            return InvalidPassword();
        }

        try
        {
            var result = await registration.CreateAccountAsync(address, password);
            return result.Succeeded ? NoContent() : InvalidPassword();
        }
        catch (Exception exception) when (MobileSessionAuthentication.IsStoreFailure(exception))
        {
            logger.LogWarning("Mobile registration unavailable. Failure type: {FailureType}.", exception.GetType().Name);
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Registration is temporarily unavailable.");
        }
    }

    [HttpPost("password-recovery/request")]
    [EnableRateLimiting(PasswordRecoveryServiceCollectionExtensions.RequestPolicy)]
    public IActionResult RequestRecovery(MobileAccountEmail request)
    {
        if (!RecoveryEnabled)
        {
            return NotFound();
        }

        if (AccountAuthInput.ReadEmail(request.Email) is not { } address)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Enter a valid email address.");
        }

        return recovery.Request(address, useMobileLink: true)
            ? Accepted()
            : Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Password recovery is temporarily busy.");
    }

    [HttpPost("password-recovery/complete")]
    [EnableRateLimiting(PasswordRecoveryServiceCollectionExtensions.ResetPolicy)]
    public async Task<IActionResult> CompleteRecoveryAsync(MobileRecoveryCompletion request, CancellationToken cancellationToken)
    {
        if (!RecoveryEnabled)
        {
            return NotFound();
        }

        if (request.UserId == Guid.Empty || AccountAuthInput.DecodeRecoveryProof(request.Proof) is not { } token)
        {
            return InvalidProof();
        }

        if (request.NewPassword is not { Length: > 0 and <= 128 } password)
        {
            return InvalidPassword();
        }

        try
        {
            var result = await recovery.CompleteAsync(request.UserId, token, password, cancellationToken);
            if (result.Succeeded)
            {
                return NoContent();
            }

            return result.Errors.Any(error => error.Code is nameof(IdentityErrorDescriber.InvalidToken) or
                nameof(IdentityErrorDescriber.ConcurrencyFailure)) ? InvalidProof() : InvalidPassword();
        }
        catch (Exception exception) when (MobileSessionAuthentication.IsStoreFailure(exception))
        {
            logger.LogWarning("Mobile password reset unavailable. Failure type: {FailureType}.", exception.GetType().Name);
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Password recovery is temporarily unavailable.");
        }
    }

    private ObjectResult InvalidProof() =>
        Problem(statusCode: StatusCodes.Status400BadRequest, title: "This link is invalid or expired. Request a new link.");

    private ObjectResult InvalidPassword() =>
        Problem(statusCode: StatusCodes.Status400BadRequest, title: "The password does not satisfy the account password policy.");
}

public sealed record MobileAccountEmail(string? Email);
public sealed record MobileRegistrationCompletion(string? Proof, string? Password);
public sealed record MobileRecoveryCompletion(Guid UserId, string? Proof, string? NewPassword);
