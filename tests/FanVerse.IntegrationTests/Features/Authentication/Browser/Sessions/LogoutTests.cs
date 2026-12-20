using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using static FanVerse.IntegrationTests.Fixtures.HttpsTestApp;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace FanVerse.IntegrationTests.Features.Authentication.Browser.Sessions;

public sealed class LogoutTests
{
    private const string ClientId = "browser-logout-test";
    private const string LoginCallback = "http://127.0.0.1:7777/callback";
    private const string LogoutCallback = "http://127.0.0.1:7777/signed-out";
    private const string LogoutPath = "/connect/logout";
    private const string AntiforgeryField = "__RequestVerificationToken";
    private const string Email = "logout-user@example.test";
    private readonly string password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) + "a!";

    [PostgresTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task Logout_WhenBrowserConfirms_ClearsCookieAndUsesValidatedRedirect(bool returnToApp, bool sendIdTokenHint)
    {
        using var certificate = CreateCertificate();
        await using var app = CreateBuilder(certificate, "browser_logout").Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await SeedAsync(app.Services);
        await app.StartAsync();
        using var browser = CreateClient(GetAddress(app), certificate, useCookies: true);
        using var api = CreateClient(GetAddress(app), certificate, useCookies: false);

        var metadata = await api.GetFromJsonAsync<JsonElement>("/.well-known/openid-configuration");
        Assert.Equal(new Uri(api.BaseAddress!, LogoutPath).AbsoluteUri,
            metadata.GetProperty("end_session_endpoint").GetString());

        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var authorizePath = QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>
        {
            [Parameters.ClientId] = ClientId,
            [Parameters.RedirectUri] = LoginCallback,
            [Parameters.ResponseType] = ResponseTypes.Code,
            [Parameters.Scope] = Scopes.OpenId,
            [Parameters.CodeChallengeMethod] = CodeChallengeMethods.Sha256,
            [Parameters.CodeChallenge] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
        });

        using var challenge = await browser.GetAsync(authorizePath);
        Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
        using var loginPage = await browser.GetAsync(challenge.Headers.Location);
        var credentials = await ReadHiddenFieldsAsync(loginPage);
        credentials["email"] = Email;
        credentials["password"] = password;
        using var signedIn = await PostFormAsync(browser, "/account/login", credentials);
        Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);
        using var authorization = await browser.GetAsync(authorizePath);
        Assert.Equal(HttpStatusCode.Redirect, authorization.StatusCode);
        Assert.Equal(LoginCallback, authorization.Headers.Location!.GetLeftPart(UriPartial.Path));

        const string state = "logout-state+&";
        JsonElement tokens = default;
        var logoutUrl = LogoutPath;
        if (returnToApp)
        {
            var code = QueryHelpers.ParseQuery(authorization.Headers.Location.Query)[Parameters.Code].ToString();
            using var exchange = await PostFormAsync(api, "/connect/token", new Dictionary<string, string>
            {
                [Parameters.GrantType] = GrantTypes.AuthorizationCode,
                [Parameters.ClientId] = ClientId,
                [Parameters.RedirectUri] = LoginCallback,
                [Parameters.Code] = code,
                [Parameters.CodeVerifier] = verifier
            });
            Assert.Equal(HttpStatusCode.OK, exchange.StatusCode);
            tokens = await exchange.Content.ReadFromJsonAsync<JsonElement>();
            logoutUrl = QueryHelpers.AddQueryString(LogoutPath, new Dictionary<string, string?>
            {
                [Parameters.ClientId] = ClientId,
                [Parameters.IdTokenHint] = sendIdTokenHint ? tokens.GetProperty(Parameters.IdToken).GetString() : null,
                [Parameters.PostLogoutRedirectUri] = LogoutCallback,
                [Parameters.State] = state
            });
        }

        using var confirmationPage = await browser.GetAsync(logoutUrl);
        var confirmation = await ReadHiddenFieldsAsync(confirmationPage);
        Assert.True(confirmationPage.Headers.CacheControl?.NoStore);
        var unprotected = new Dictionary<string, string>(confirmation);
        Assert.True(unprotected.Remove(AntiforgeryField));
        using var missingAntiforgery = await PostFormAsync(browser, LogoutPath, unprotected);
        Assert.Equal(HttpStatusCode.BadRequest, missingAntiforgery.StatusCode);

        var unregistered = new Dictionary<string, string>(confirmation)
        {
            [Parameters.ClientId] = ClientId,
            [Parameters.PostLogoutRedirectUri] = "https://unregistered.example.test/return"
        };
        using var deniedRedirect = await PostFormAsync(browser, LogoutPath, unregistered);
        Assert.Equal(HttpStatusCode.BadRequest, deniedRedirect.StatusCode);
        Assert.Null(deniedRedirect.Headers.Location);

        using var stillSignedIn = await browser.GetAsync(authorizePath);
        Assert.Equal(HttpStatusCode.Redirect, stillSignedIn.StatusCode);
        Assert.Equal(LoginCallback, stillSignedIn.Headers.Location!.GetLeftPart(UriPartial.Path));
        Assert.False(string.IsNullOrEmpty(QueryHelpers.ParseQuery(stillSignedIn.Headers.Location.Query)[Parameters.Code]));

        using var completed = await PostFormAsync(browser, LogoutPath, confirmation);
        Assert.Equal(HttpStatusCode.Redirect, completed.StatusCode);
        var destination = completed.Headers.Location!;
        if (returnToApp)
        {
            Assert.Equal(LogoutCallback, destination.GetLeftPart(UriPartial.Path));
            Assert.Equal(state, QueryHelpers.ParseQuery(destination.Query)[Parameters.State].ToString());

            var accessToken = tokens.GetProperty(Parameters.AccessToken).GetString()!;
            api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var activeApp = await api.GetAsync("/v1/me");
            Assert.Equal(HttpStatusCode.OK, activeApp.StatusCode);
            api.DefaultRequestHeaders.Authorization = null;
            using var revoked = await PostFormAsync(api, "/connect/revoke", new Dictionary<string, string>
            {
                [Parameters.ClientId] = ClientId,
                [Parameters.Token] = accessToken
            });
            Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
            api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var signedOutApp = await api.GetAsync("/v1/me");
            Assert.Equal(HttpStatusCode.Unauthorized, signedOutApp.StatusCode);
        }
        else
        {
            Assert.Equal("/account/logout-complete", destination.OriginalString);
            using var completionPage = await browser.GetAsync(destination);
            Assert.Equal(HttpStatusCode.OK, completionPage.StatusCode);
        }

        using var nextAuthorization = await browser.GetAsync(authorizePath);
        Assert.Equal(HttpStatusCode.Redirect, nextAuthorization.StatusCode);
        Assert.Equal("/account/login", nextAuthorization.Headers.Location!.AbsolutePath, ignoreCase: true);
    }

    private async Task SeedAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.True(await db.Database.EnsureCreatedAsync());
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True((await users.CreateAsync(new ApplicationUser { Email = Email, UserName = Email }, password)).Succeeded);
        var clients = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        await clients.CreateAsync(new OpenIddictApplicationDescriptor
        {
            ClientId = ClientId,
            ApplicationType = ApplicationTypes.Native,
            ClientType = ClientTypes.Public,
            ConsentType = ConsentTypes.Implicit,
            RedirectUris = { new Uri(LoginCallback) },
            PostLogoutRedirectUris = { new Uri(LogoutCallback) },
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.EndSession,
                Permissions.Endpoints.Revocation,
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.ResponseTypes.Code
            }
        });
    }

    private static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client, string path, Dictionary<string, string> fields)
    {
        using var content = new FormUrlEncodedContent(fields);
        return await client.PostAsync(path, content);
    }

    private sealed class PostgresTheoryAttribute : TheoryAttribute
    {
        public PostgresTheoryAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TestConnectionVariable)))
            {
                Skip = $"Set {TestConnectionVariable} to an isolated PostgreSQL test instance.";
            }
        }
    }
}
