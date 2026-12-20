using System.Data.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace FanVerse.Api.Features.Authentication.PasswordRecovery;

[Route("account")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestFormLimits(ValueCountLimit = 8, ValueLengthLimit = 8192)]
public sealed class PasswordRecoveryController(
    PasswordRecovery recovery,
    IConfiguration configuration,
    ILogger<PasswordRecoveryController> logger) : Controller
{
    private const string ForgotView = "~/Features/Authentication/PasswordRecovery/Views/Forgot.cshtml";
    private const string ResetView = "~/Features/Authentication/PasswordRecovery/Views/Reset.cshtml";
    private const string StatusView = "~/Features/Authentication/PasswordRecovery/Views/Status.cshtml";

    [HttpGet("forgot-password")]
    public IActionResult Forgot() => View(ForgotView);

    [HttpPost("forgot-password")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(PasswordRecoveryServiceCollectionExtensions.RequestPolicy)]
    public IActionResult RequestLink([FromForm] string? email)
    {
        if (AccountAuthInput.ReadEmail(email) is not { } address)
        {
            return Error(ForgotView, "Enter a valid email address.");
        }

        if (!recovery.Request(address))
        {
            return Error(ForgotView, "Password recovery is busy. Please try again later.",
                StatusCodes.Status503ServiceUnavailable);
        }

        return RedirectToAction(nameof(CheckEmail));
    }

    [HttpGet("forgot-password/check-email")]
    public IActionResult CheckEmail() =>
        View(StatusView, "If this email can be used for recovery, you will receive a link to reset your password.");

    [HttpGet("reset-password")]
    public async Task<IActionResult> ResetAsync([FromQuery] Guid userId, [FromQuery] string? proof)
    {
        var token = AccountAuthInput.DecodeRecoveryProof(proof);
        return token is not null && await recovery.IsValidAsync(userId, token)
            ? View(ResetView, new PasswordResetForm(userId, proof!))
            : InvalidProof();
    }

    [HttpPost("reset-password")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(PasswordRecoveryServiceCollectionExtensions.ResetPolicy)]
    public async Task<IActionResult> SubmitResetAsync([FromForm] Guid userId, [FromForm] string? proof,
        [FromForm] string? password, [FromForm] string? confirmPassword, CancellationToken cancellationToken)
    {
        var token = AccountAuthInput.DecodeRecoveryProof(proof);
        if (token is null || !await recovery.IsValidAsync(userId, token))
        {
            return InvalidProof();
        }

        var form = new PasswordResetForm(userId, proof!);
        if (password is not { Length: > 0 and <= 128 } ||
            !string.Equals(password, confirmPassword, StringComparison.Ordinal))
        {
            return Error(ResetView, "Enter matching passwords of up to 128 characters.", model: form);
        }

        IdentityResult result;
        try
        {
            result = await recovery.CompleteAsync(userId, token, password, cancellationToken);
        }
        catch (Exception exception) when (exception is DbException or DbUpdateException or TimeoutException or
            InvalidOperationException { InnerException: DbException or DbUpdateException or TimeoutException })
        {
            logger.LogWarning("Password recovery could not complete. Failure type: {FailureType}.", exception.GetType().Name);
            return Error(ResetView, "Password recovery is temporarily unavailable. Please try again.",
                StatusCodes.Status503ServiceUnavailable, form);
        }

        if (result.Succeeded)
        {
            return RedirectToAction(nameof(Completed));
        }

        if (result.Errors.Any(error => error.Code is nameof(IdentityErrorDescriber.InvalidToken) or
            nameof(IdentityErrorDescriber.ConcurrencyFailure)))
        {
            return InvalidProof();
        }

        return Error(ResetView, string.Join(" ", result.Errors.Select(error => error.Description)), model: form);
    }

    [HttpGet("reset-password/completed")]
    public IActionResult Completed() => View(StatusView, "Your password was reset. Sign in again with your new password.");

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        context.HttpContext.Response.Headers["Referrer-Policy"] = "no-referrer";
        if (!configuration.GetValue<bool>(PasswordRecoveryServiceCollectionExtensions.EnabledSetting))
        {
            context.Result = NotFound();
        }
    }

    private IActionResult InvalidProof() => Error(ForgotView, "This reset link is invalid or expired. Request a new link.");

    private IActionResult Error(string view, string message, int statusCode = StatusCodes.Status400BadRequest,
        PasswordResetForm? model = null)
    {
        Response.StatusCode = statusCode;
        ViewData["RecoveryError"] = message;
        return View(view, model);
    }

}

public sealed record PasswordResetForm(Guid UserId, string Proof);
