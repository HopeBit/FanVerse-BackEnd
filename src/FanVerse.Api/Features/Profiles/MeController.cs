using Asp.Versioning;
using FanVerse.Api.Features.Authentication.Mobile.Sessions;
using FanVerse.Application.Features.Profiles;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;

namespace FanVerse.Api.Features.Profiles;

[ApiController]
[ApiVersion(1.0)]
[Route("v{version:apiVersion}/me")]
[Authorize(Policy = MobileSessionAuthentication.ProfilePolicy)]
public class MeController(IUserProfileStore profiles) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("Get the current user's profile")]
    [ProducesResponseType(typeof(MeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<MeResponse>> GetAsync(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.GetClaim(OpenIddictConstants.Claims.Subject), out var userId))
        {
            return InvalidToken();
        }

        return ProfileResponse(await profiles.GetAsync(userId, cancellationToken));
    }

    [HttpPatch]
    [EndpointSummary("Update the current user's profile")]
    [EndpointDescription("Omitted fields keep their stored values. Display names are trimmed. Supported locales are ar and en.")]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(MeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<MeResponse>> PatchAsync([FromBody] UpdateMeRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.GetClaim(OpenIddictConstants.Claims.Subject), out var userId))
        {
            return InvalidToken();
        }

        var (patch, errors) = ProfilePatch.Create(request.DisplayName, request.Locale);
        if (patch is null)
        {
            return ValidationProblem(new ValidationProblemDetails(errors) { Status = StatusCodes.Status400BadRequest });
        }

        return ProfileResponse(await profiles.UpdateAsync(userId, patch, cancellationToken));
    }

    private ActionResult<MeResponse> ProfileResponse(UserProfile? profile) =>
        profile is null ? InvalidToken() : Ok(new MeResponse(profile.UserId, profile.DisplayName, profile.Locale));

    private ChallengeResult InvalidToken()
    {
        var properties = new AuthenticationProperties();
        properties.Items[OpenIddictValidationAspNetCoreConstants.Properties.Error] = OpenIddictConstants.Errors.InvalidToken;
        return Challenge(properties, MobileSessionAuthentication.ProfileScheme);
    }
}
