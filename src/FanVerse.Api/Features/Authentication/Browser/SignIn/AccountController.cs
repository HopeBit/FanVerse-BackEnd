using FanVerse.Infrastructure.Features.Authentication.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace FanVerse.Api.Features.Authentication.Browser.SignIn;

public class AccountController(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager) : Controller
{
    private const string LoginView = "~/Features/Authentication/Browser/SignIn/Views/Login.cshtml";

    [HttpGet("/account/login")]
    public IActionResult Login([FromQuery] string? returnUrl)
    {
        if (string.IsNullOrEmpty(returnUrl) || !Url.IsLocalUrl(returnUrl))
        {
            return BadRequest();
        }
        return View(LoginView, returnUrl);
    }

    [HttpPost("/account/login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LoginAsync(
        [FromForm] string? email,
        [FromForm] string? password,
        [FromForm] string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password)
            || string.IsNullOrEmpty(returnUrl) || !Url.IsLocalUrl(returnUrl))
        {
            return BadRequest();
        }

        var user = await userManager.FindByEmailAsync(email.Trim());

        if (user is not null)
        {
            var result = await signInManager.PasswordSignInAsync(
                user, password, isPersistent: false, lockoutOnFailure: true);

            if (result.Succeeded)
            {
                return LocalRedirect(returnUrl);
            }
        }

        ViewData["LoginError"] = "Invalid email or password.";
        Response.StatusCode = StatusCodes.Status400BadRequest;
        return View(LoginView, returnUrl);
    }
}
