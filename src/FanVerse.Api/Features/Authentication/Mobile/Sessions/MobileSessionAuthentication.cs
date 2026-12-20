using System.Data.Common;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using FanVerse.Application.Features.Authentication.Mobile.Sessions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using OpenIddict.Abstractions;

namespace FanVerse.Api.Features.Authentication.Mobile.Sessions;

internal sealed class MobileSessionAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IMobileSessionStore sessions,
    IOptionsMonitor<MobileAuthOptions> mobileOptions) : AuthenticationHandler<AuthenticationSchemeOptions>(
        options, logger, encoder)
{
    public const string SchemeName = "FanVerse.MobileSession";
    public const string ProfileScheme = "FanVerse.ProfileBearer";
    public const string ProfilePolicy = "FanVerse.Profile";
    private bool storeUnavailable;

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!mobileOptions.CurrentValue.ValidationEnabled ||
            MobileCredential.Digest(ReadBearer(Request), MobileCredentialKind.Access) is not { } digest)
        {
            return AuthenticateResult.NoResult();
        }

        try
        {
            var userId = await sessions.FindAuthenticatedUserAsync(digest, Context.RequestAborted);
            if (userId is null)
            {
                return AuthenticateResult.Fail("Invalid access credential.");
            }

            var identity = new ClaimsIdentity(
                [new Claim(OpenIddictConstants.Claims.Subject, userId.Value.ToString())], SchemeName);
            return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
        }
        catch (Exception exception) when (IsStoreFailure(exception))
        {
            storeUnavailable = true;
            Logger.LogWarning("Mobile access validation unavailable. Failure type: {FailureType}.", exception.GetType().Name);
            return AuthenticateResult.Fail("Mobile session validation unavailable.");
        }
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        if (storeUnavailable)
        {
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return Task.CompletedTask;
        }

        Response.Headers.WWWAuthenticate = "Bearer";
        return base.HandleChallengeAsync(properties);
    }

    public static string? ReadBearer(HttpRequest request)
    {
        var values = request.Headers[HeaderNames.Authorization];
        if (values.Count != 1 || values[0] is not { Length: > 0 and <= 16384 } value ||
            !AuthenticationHeaderValue.TryParse(value, out var header) ||
            !string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) ||
            header.Parameter is not { Length: > 0 } token)
        {
            return null;
        }

        return token.Any(static character => char.IsWhiteSpace(character) || character == ',') ? null : token;
    }

    public static bool IsStoreFailure(Exception exception) =>
        exception is DbException or DbUpdateException or TimeoutException or
            InvalidOperationException { InnerException: DbException or DbUpdateException or TimeoutException };
}
