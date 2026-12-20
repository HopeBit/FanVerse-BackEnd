using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.RateLimiting;

namespace FanVerse.Api.Features.Authentication.Registration;

[Route("account/register")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestFormLimits(ValueCountLimit = 8, ValueLengthLimit = 8192)]
public sealed class RegistrationController(
    AccountRegistration registration,
    IConfiguration configuration,
    ILogger<RegistrationController> logger) : Controller
{
    private const string StartView = "~/Features/Authentication/Registration/Views/Start.cshtml";
    private const string CompleteView = "~/Features/Authentication/Registration/Views/Complete.cshtml";
    private const string StatusView = "~/Features/Authentication/Registration/Views/Status.cshtml";

    [HttpGet("")]
    public IActionResult Start() => View(StartView);

    [HttpPost("")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RegistrationServiceCollectionExtensions.RequestLinkPolicy)]
    public async Task<IActionResult> StartAsync([FromForm] string? email, CancellationToken cancellationToken)
    {
        if (AccountAuthInput.ReadEmail(email) is not { } address)
        {
            return InvalidForm(StartView, "Enter a valid email address.");
        }

        try
        {
            await registration.SendVerificationAsync(address, cancellationToken);
        }
        catch (RegistrationEmailDeliveryException exception)
        {
            logger.LogWarning("Registration email delivery failed. Failure type: {FailureType}.",
                exception.InnerException!.GetType().Name);
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            ViewData["RegistrationError"] = "Email delivery is temporarily unavailable. Please try again later.";
            return View(StartView);
        }

        return RedirectToAction(nameof(CheckEmail));
    }

    [HttpGet("check-email")]
    public IActionResult CheckEmail() => View(StatusView, "Check your email for a link to continue registration.");

    [HttpGet("complete")]
    public IActionResult Complete([FromQuery] string? proof) =>
        registration.ReadVerifiedAddress(proof) is not null
            ? View(CompleteView, proof)
            : InvalidProof();

    [HttpPost("complete")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RegistrationServiceCollectionExtensions.CompleteRegistrationPolicy)]
    public async Task<IActionResult> CompleteAsync([FromForm] string? proof, [FromForm] string? password,
        [FromForm] string? confirmPassword)
    {
        var email = registration.ReadVerifiedAddress(proof);
        if (email is null)
        {
            return InvalidProof();
        }

        if (password is not { Length: > 0 and <= 128 } ||
            !string.Equals(password, confirmPassword, StringComparison.Ordinal))
        {
            return InvalidForm(CompleteView, "Enter matching passwords of up to 128 characters.", proof);
        }

        var result = await registration.CreateAccountAsync(email, password);
        if (!result.Succeeded)
        {
            var message = string.Join(" ", result.Errors.Select(error => error.Description));
            return InvalidForm(CompleteView, message, proof);
        }

        return RedirectToAction(nameof(Completed));
    }

    [HttpGet("completed")]
    public IActionResult Completed() =>
        View(StatusView, "Registration is complete. Return to the FanVerse app to sign in.");

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        context.HttpContext.Response.Headers["Referrer-Policy"] = "no-referrer";
        if (!configuration.GetValue<bool>("Auth:Registration:Enabled"))
        {
            context.Result = NotFound();
        }
    }

    private IActionResult InvalidProof() =>
        InvalidForm(StartView, "This registration link is invalid or expired. Request a new link.");

    private IActionResult InvalidForm(string view, string message, string? proof = null)
    {
        Response.StatusCode = StatusCodes.Status400BadRequest;
        ViewData["RegistrationError"] = message;
        return View(view, proof);
    }
}
