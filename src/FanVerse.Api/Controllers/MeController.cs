using Asp.Versioning;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;

namespace FanVerse.Api.Controllers;

[ApiController]
[ApiVersion(1.0)]
[Route("v{version:apiVersion}/me")]
[Authorize(AuthenticationSchemes =OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)]
public class MeController() : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(MeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<MeResponse> Get()
    {
        var subject = User.GetClaim(OpenIddictConstants.Claims.Subject);
        if(!Guid.TryParse(subject, out var userId))
        {
            var properties = new AuthenticationProperties();
            properties.Items[OpenIddictValidationAspNetCoreConstants.Properties.Error] = OpenIddictConstants.Errors.InvalidToken;
            return Challenge(properties,OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        }
        return Ok(new MeResponse(userId));
    }

}
public sealed record MeResponse(Guid UserId);
