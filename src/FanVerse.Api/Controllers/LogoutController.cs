using FanVerse.Infrastructure.Identity;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Server.AspNetCore;

namespace FanVerse.Api.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LogoutController(SignInManager<ApplicationUser> signInManager) : Controller
{
    [HttpGet("/connect/logout")]
    public IActionResult Confirm()
    {
        if (HttpContext.GetOpenIddictServerRequest() is not { } request)
        {
            return BadRequest();
        }

        Response.Headers["Referrer-Policy"] = "no-referrer";
        return View(request);
    }

    [HttpPost("/connect/logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CompleteAsync()
    {
        if (HttpContext.GetOpenIddictServerRequest() is null)
        {
            return BadRequest();
        }

        await signInManager.SignOutAsync();
        return SignOut(new AuthenticationProperties { RedirectUri = Url.Action(nameof(Completed)) },
            OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    [HttpGet("/account/logout-complete")]
    public IActionResult Completed() => Content("You have signed out of FanVerse in this browser.");
}
