using Asp.Versioning;
using FanVerse.Api.Features.Authentication.PasswordRecovery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace FanVerse.Api.Features.Authentication.Mobile.Accounts;

[ApiController]
[ApiVersionNeutral]
[AllowAnonymous]
[RequireHttps]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MobileAccountLinkController(
    IOptionsMonitor<MobileAuthOptions> options, IConfiguration configuration) : ControllerBase
{
    [HttpGet(MobileAccountLinks.Registration)]
    public IActionResult Registration() => ShowInstructions("Auth:Registration:Enabled");

    [HttpGet(MobileAccountLinks.Recovery)]
    public IActionResult Recovery() => ShowInstructions(PasswordRecoveryServiceCollectionExtensions.EnabledSetting);

    private IActionResult ShowInstructions(string feature)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return options.CurrentValue.AccountLinksEnabled && configuration.GetValue<bool>(feature)
            ? Content("Open the link on a device with FanVerse installed, or request a new link from the app.", "text/plain")
            : NotFound();
    }
}
