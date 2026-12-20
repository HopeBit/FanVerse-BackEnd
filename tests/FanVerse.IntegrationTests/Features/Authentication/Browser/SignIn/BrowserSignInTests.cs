using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using static FanVerse.IntegrationTests.Fixtures.HttpsTestApp;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace FanVerse.IntegrationTests.Features.Authentication.Browser.SignIn;

public sealed class BrowserSignInTests
{
    private const string LoginPath = "/account/login";
    private const string DefaultReturn = "/v1/me";
    private const string ClientId = "fanverse-browser-sign-in-fixture";
    private const string Callback = "https://client.example.test/callback";
    private const string Email = "browser-fan@example.test";
    private const string Password = "Browser!FixturePassword88";
    private const string GenericError = "Invalid email or password.";

    [PostgresFact]
    public async Task SignIn_WhenCredentialsAreValid_ContinuesThroughRegisteredWebClient()
    {
        await using var host = await StartAsync();
        var (authorize, state, verifier) = AuthorizeRequest();
        using (var challenge = await host.Browser.GetAsync(authorize))
        {
            Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
            var login = challenge.Headers.Location!;
            Assert.Equal(LoginPath, login.AbsolutePath, ignoreCase: true);
            Assert.Equal(authorize, QueryHelpers.ParseQuery(login.Query)["ReturnUrl"].ToString());

            using var page = await host.Browser.GetAsync(login.PathAndQuery);
            var form = await ReadHiddenFieldsAsync(page);
            Assert.Equal(authorize, form["ReturnUrl"]);
            Assert.False(string.IsNullOrEmpty(form["__RequestVerificationToken"]));
            AssertNoApplicationCookie(page);

            form["Email"] = $"  {Email.ToUpperInvariant()}  ";
            form["Password"] = Password;
            using var signedIn = await PostFormAsync(host.Browser, form);
            Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);
            Assert.Equal(authorize, signedIn.Headers.Location?.OriginalString);
            Assert.Contains(ApplicationCookies(signedIn), cookie =>
                cookie.Contains("; secure", StringComparison.OrdinalIgnoreCase) &&
                cookie.Contains("; httponly", StringComparison.OrdinalIgnoreCase) &&
                !cookie.Contains("; expires=", StringComparison.OrdinalIgnoreCase));
        }

        using var authorization = await host.Browser.GetAsync(authorize);
        Assert.Equal(HttpStatusCode.Redirect, authorization.StatusCode);
        var callback = authorization.Headers.Location!;
        Assert.Equal(Callback, callback.GetLeftPart(UriPartial.Path));
        var parameters = QueryHelpers.ParseQuery(callback.Query);
        Assert.Equal(state, parameters["state"].ToString());
        Assert.False(string.IsNullOrEmpty(parameters["code"]));
        Assert.False(parameters.ContainsKey("error"));

        var grant = new Dictionary<string, string>
        {
            ["grant_type"] = GrantTypes.AuthorizationCode,
            ["client_id"] = ClientId,
            ["redirect_uri"] = Callback,
            ["code"] = parameters["code"].ToString(),
            ["code_verifier"] = verifier
        };
        using var bearerClient = CreateClient(GetAddress(host.App), host.Certificate, useCookies: false);
        using var exchanged = await bearerClient.PostAsync("/connect/token", new FormUrlEncodedContent(grant));
        Assert.Equal(HttpStatusCode.OK, exchanged.StatusCode);
        AssertNoApplicationCookie(exchanged);
        var tokens = await exchanged.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Bearer", tokens.GetProperty("token_type").GetString(), ignoreCase: true);
        Assert.False(string.IsNullOrEmpty(tokens.GetProperty("id_token").GetString()));
        Assert.False(tokens.TryGetProperty("refresh_token", out _));
        using var profileRequest = new HttpRequestMessage(HttpMethod.Get, "/v1/me");
        profileRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.GetProperty("access_token").GetString());
        using var profile = await bearerClient.SendAsync(profileRequest);
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
        var body = await profile.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(host.UserId, body.GetProperty("userId").GetGuid());
        using var cookieOnly = await host.Browser.GetAsync("/v1/me");
        Assert.Equal(HttpStatusCode.Unauthorized, cookieOnly.StatusCode);

        using var reused = await bearerClient.PostAsync("/connect/token", new FormUrlEncodedContent(grant));
        await AssertTokenRejectedAsync(reused, Errors.InvalidGrant);
        var (nextAuthorize, nextState, _) = AuthorizeRequest();
        using var another = await host.Browser.GetAsync(nextAuthorize);
        Assert.Equal(HttpStatusCode.Redirect, another.StatusCode);
        var nextCallback = another.Headers.Location!;
        Assert.Equal(Callback, nextCallback.GetLeftPart(UriPartial.Path));
        var next = QueryHelpers.ParseQuery(nextCallback.Query);
        Assert.Equal(nextState, next["state"].ToString());
        Assert.False(string.IsNullOrEmpty(next["code"]));
    }

    [PostgresFact]
    public async Task Login_WhenReturnUrlIsInvalid_RejectsGetAndPost()
    {
        await using var host = await StartAsync();
        var form = await LoginFormAsync(host.Browser);
        foreach (var returnUrl in new[] { null, "", "https://outside.example.test/", "//outside.example.test/" })
        {
            var path = returnUrl is null ? LoginPath : QueryHelpers.AddQueryString(LoginPath, "returnUrl", returnUrl);
            using var get = await host.Browser.GetAsync(path);
            AssertFormRejected(get);

            var invalid = new Dictionary<string, string>(form);
            if (returnUrl is null)
            {
                invalid.Remove("ReturnUrl");
            }
            else
            {
                invalid["ReturnUrl"] = returnUrl;
            }
            using var post = await PostFormAsync(host.Browser, invalid);
            AssertFormRejected(post);
        }
    }

    [PostgresFact]
    public async Task Login_WhenFormIsIncomplete_RejectsWithoutSigningIn()
    {
        await using var host = await StartAsync();
        var form = await LoginFormAsync(host.Browser);
        foreach (var (field, invalidValue) in new[] { ("Email", null), ("Email", "  "), ("Password", null), ("Password", "") })
        {
            var invalid = new Dictionary<string, string>(form);
            if (invalidValue is null)
            {
                invalid.Remove(field);
            }
            else
            {
                invalid[field] = invalidValue;
            }
            using var response = await PostFormAsync(host.Browser, invalid);
            AssertFormRejected(response);
        }
    }

    [PostgresFact]
    public async Task Login_WhenAntiforgeryProofIsMissingOrInvalid_RejectsWithoutSigningIn()
    {
        await using var host = await StartAsync();
        var form = await LoginFormAsync(host.Browser);
        var missing = new Dictionary<string, string>(form);
        missing.Remove("__RequestVerificationToken");
        using var missingProof = await PostFormAsync(host.Browser, missing);
        AssertFormRejected(missingProof);
        using var alteredProof = await PostFormAsync(host.Browser, new(form) { ["__RequestVerificationToken"] = "invalid" });
        AssertFormRejected(alteredProof);
        using var otherBrowser = CreateClient(GetAddress(host.App), host.Certificate, useCookies: true);
        await LoginFormAsync(otherBrowser);
        using var mismatchedCookie = await PostFormAsync(otherBrowser, form);
        AssertFormRejected(mismatchedCookie);
    }

    [PostgresFact]
    public async Task Login_WhenCredentialsCannotSignIn_ReturnsTheSameError()
    {
        await using var host = await StartAsync();
        await using var scope = host.App.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await CreateUserAsync(users, "unconfirmed@example.test", confirmed: false);
        var locked = await CreateUserAsync(users, "locked@example.test");
        Assert.True((await users.SetLockoutEndDateAsync(locked, DateTimeOffset.UtcNow.AddHours(1))).Succeeded);
        await CreateUserAsync(users, "passwordless@example.test", password: null);
        var requiresTwoFactor = await CreateUserAsync(users, "two-factor@example.test");
        Assert.True((await users.SetTwoFactorEnabledAsync(requiresTwoFactor, true)).Succeeded);
        Assert.NotEmpty(await users.GetValidTwoFactorProvidersAsync(requiresTwoFactor));

        var form = await LoginFormAsync(host.Browser);
        var fixtures = new[]
        {
            (Email, "wrong"), ("unknown@example.test", Password), ("unconfirmed@example.test", Password),
            ("locked@example.test", Password), ("passwordless@example.test", Password), ("two-factor@example.test", Password)
        };
        foreach (var (email, password) in fixtures)
        {
            using var result = await PostFormAsync(host.Browser, new(form) { ["Email"] = email, ["Password"] = password });
            await AssertCredentialFailureAsync(result);
        }
        var (authorize, _, _) = AuthorizeRequest();
        using var denied = await host.Browser.GetAsync(authorize);
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        Assert.Equal(LoginPath, denied.Headers.Location!.AbsolutePath, ignoreCase: true);
    }

    [PostgresFact]
    public async Task Login_WhenFailuresTriggerLockout_RequiresLockoutExpiry()
    {
        await using var host = await StartAsync();
        var form = await LoginFormAsync(host.Browser);
        var wrong = new Dictionary<string, string>(form) { ["Password"] = "wrong" };
        var maximum = host.App.Services.GetRequiredService<IOptions<IdentityOptions>>().Value.Lockout.MaxFailedAccessAttempts;
        using (var first = await PostFormAsync(host.Browser, wrong))
        {
            await AssertCredentialFailureAsync(first);
        }
        await using (var firstAttempt = host.App.Services.CreateAsyncScope())
        {
            var db = firstAttempt.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(1, await db.Users.Where(user => user.Id == host.UserId).Select(user => user.AccessFailedCount).SingleAsync());
        }
        using (var success = await PostFormAsync(host.Browser, form))
        {
            Assert.Equal(HttpStatusCode.Redirect, success.StatusCode);
            Assert.NotEmpty(ApplicationCookies(success));
        }
        await using (var verification = host.App.Services.CreateAsyncScope())
        {
            var db = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(0, await db.Users.Where(user => user.Id == host.UserId).Select(user => user.AccessFailedCount).SingleAsync());
        }

        using var fresh = CreateClient(GetAddress(host.App), host.Certificate, useCookies: true);
        form = await LoginFormAsync(fresh);
        wrong = new(form) { ["Password"] = "wrong" };
        for (var attempt = 0; attempt < maximum; attempt++)
        {
            using var failure = await PostFormAsync(fresh, wrong);
            await AssertCredentialFailureAsync(failure);
        }
        using var locked = await PostFormAsync(fresh, form);
        await AssertCredentialFailureAsync(locked);
        await using var scope = host.App.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(host.UserId.ToString());
        Assert.NotNull(user);
        Assert.True(await users.IsLockedOutAsync(user));
        Assert.True((await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(-1))).Succeeded);
        using var recovered = await PostFormAsync(fresh, form);
        Assert.Equal(HttpStatusCode.Redirect, recovered.StatusCode);
        Assert.NotEmpty(ApplicationCookies(recovered));
    }

    [PostgresTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Authorize_WhenSignedInAccountBecomesIneligible_DoesNotIssueCode(bool unconfirmEmail)
    {
        await using var host = await StartAsync();
        var form = await LoginFormAsync(host.Browser);
        using var signedIn = await PostFormAsync(host.Browser, form);
        Assert.NotEmpty(ApplicationCookies(signedIn));
        await using var scope = host.App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = await db.Users.SingleAsync(account => account.Id == host.UserId);
        if (unconfirmEmail)
        {
            user.EmailConfirmed = false;
        }
        else
        {
            user.LockoutEnd = DateTimeOffset.UtcNow.AddHours(1);
        }
        await db.SaveChangesAsync();

        var (authorize, state, _) = AuthorizeRequest();
        using var denied = await host.Browser.GetAsync(authorize);
        AssertAuthorizationError(denied, state, Errors.AccessDenied);
    }

    [PostgresTheory]
    [InlineData("client_id", "unknown-client", null)]
    [InlineData("code_challenge", null, null)]
    [InlineData("prompt", "login", Errors.AccessDenied)]
    [InlineData("max_age", "120", Errors.AccessDenied)]
    [InlineData("client_id", "explicit-consent", Errors.AccessDenied)]
    [InlineData("scope", "openid offline_access", null)]
    public async Task Authorize_WhenRequestIsUnsupported_DoesNotIssueCode(string field, string? value, string? callbackError)
    {
        await using var host = await StartAsync();
        var (authorize, state, _) = AuthorizeRequest(field, value);
        using var response = await host.Browser.GetAsync(authorize);
        if (callbackError is not null)
        {
            AssertAuthorizationError(response, state, callbackError);
        }
        else
        {
            AssertFormRejected(response);
        }
    }

    [PostgresFact]
    public async Task Authorize_WhenWebClientWithRefreshPermissionRequestsOfflineAccess_RejectsTheRequest()
    {
        await using var host = await StartAsync();
        var (authorize, state, _) = AuthorizeRequest(clientId: "web-with-refresh-permission", scopes: "openid offline_access");
        using var denied = await host.Browser.GetAsync(authorize);
        AssertAuthorizationError(denied, state, Errors.AccessDenied);
    }

    [PostgresFact]
    public async Task Token_WhenPasswordGrantIsRequested_RejectsIt()
    {
        await using var host = await StartAsync();
        using var response = await host.Browser.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = GrantTypes.Password,
            ["client_id"] = ClientId,
            ["username"] = Email,
            ["password"] = Password
        }));
        await AssertTokenRejectedAsync(response, Errors.UnsupportedGrantType);
    }

    [PostgresFact]
    public async Task Login_WhenAccountLookupFails_IssuesNoCookieAndAllowsRetry()
    {
        var failure = new AccountLookupFailure();
        await using var host = await StartAsync(failure);
        var form = await LoginFormAsync(host.Browser);
        failure.Arm();
        using var unavailable = await PostFormAsync(host.Browser, form);
        Assert.Equal(HttpStatusCode.InternalServerError, unavailable.StatusCode);
        AssertNoApplicationCookie(unavailable);
        Assert.DoesNotContain("Injected", await unavailable.Content.ReadAsStringAsync());
        using var retried = await PostFormAsync(host.Browser, form);
        Assert.Equal(HttpStatusCode.Redirect, retried.StatusCode);
        Assert.NotEmpty(ApplicationCookies(retried));
    }

    private static (string Url, string State, string Verifier) AuthorizeRequest(string? field = null, string? value = null,
        string clientId = ClientId, string scopes = Scopes.OpenId)
    {
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var state = Guid.NewGuid().ToString("N");
        var parameters = new Dictionary<string, string?>
        {
            ["client_id"] = clientId,
            ["redirect_uri"] = Callback,
            ["response_type"] = ResponseTypes.Code,
            ["scope"] = scopes,
            ["state"] = state,
            ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))),
            ["code_challenge_method"] = CodeChallengeMethods.Sha256
        };
        if (field is not null)
        {
            parameters[field] = value;
        }
        return (QueryHelpers.AddQueryString("/connect/authorize", parameters), state, verifier);
    }

    private static void AssertAuthorizationError(HttpResponseMessage response, string state, string error)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var callback = response.Headers.Location!;
        Assert.Equal(Callback, callback.GetLeftPart(UriPartial.Path));
        var parameters = QueryHelpers.ParseQuery(callback.Query);
        Assert.Equal(state, parameters["state"].ToString());
        Assert.Equal(error, parameters["error"].ToString());
        Assert.False(parameters.ContainsKey("code"));
        AssertNoApplicationCookie(response);
    }

    private static async Task AssertTokenRejectedAsync(HttpResponseMessage response, string error)
    {
        AssertFormRejected(response);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(error, body.GetProperty("error").GetString());
        Assert.False(body.TryGetProperty("access_token", out _));
        Assert.False(body.TryGetProperty("refresh_token", out _));
        Assert.False(body.TryGetProperty("id_token", out _));
    }

    private static async Task<Dictionary<string, string>> LoginFormAsync(HttpClient browser)
    {
        using var response = await browser.GetAsync(QueryHelpers.AddQueryString(LoginPath, "returnUrl", DefaultReturn));
        var form = await ReadHiddenFieldsAsync(response);
        form["Email"] = Email;
        form["Password"] = Password;
        return form;
    }

    private static Task<HttpResponseMessage> PostFormAsync(HttpClient browser, Dictionary<string, string> form) =>
        browser.PostAsync(LoginPath, new FormUrlEncodedContent(form));

    private static async Task AssertCredentialFailureAsync(HttpResponseMessage response)
    {
        AssertFormRejected(response);
        Assert.Contains($"<p role=\"alert\">{GenericError}</p>", await response.Content.ReadAsStringAsync());
    }

    private static void AssertFormRejected(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
        AssertNoApplicationCookie(response);
    }

    private static void AssertNoApplicationCookie(HttpResponseMessage response) => Assert.Empty(ApplicationCookies(response));

    private static IEnumerable<string> ApplicationCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.Where(cookie => cookie.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal))
            : [];

    private static async Task<ApplicationUser> CreateUserAsync(UserManager<ApplicationUser> users, string email,
        bool confirmed = true, string? password = Password)
    {
        var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = confirmed };
        var result = password is null ? await users.CreateAsync(user) : await users.CreateAsync(user, password);
        Assert.True(result.Succeeded);
        return user;
    }

    private static async Task<BrowserHost> StartAsync(IInterceptor? interceptor = null)
    {
        var certificate = CreateCertificate();
        var builder = CreateBuilder(certificate, "fanverse_browser_sign_in", interceptor);
        builder.Services.Configure<IdentityOptions>(options => options.SignIn.RequireConfirmedEmail = true);
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.True(await db.Database.EnsureCreatedAsync());
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await CreateUserAsync(users, Email);
            var applications = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            await RegisterClientAsync(ClientId, ConsentTypes.Implicit);
            await RegisterClientAsync("explicit-consent", ConsentTypes.Explicit);
            await RegisterClientAsync("web-with-refresh-permission", ConsentTypes.Implicit, allowRefresh: true);
            await app.StartAsync();
            return new BrowserHost(app, certificate, CreateClient(GetAddress(app), certificate, useCookies: true), user.Id);

            async Task RegisterClientAsync(string clientId, string consentType, bool allowRefresh = false)
            {
                var client = new OpenIddictApplicationDescriptor
                {
                    ClientId = clientId,
                    ClientType = ClientTypes.Public,
                    ApplicationType = ApplicationTypes.Web,
                    ConsentType = consentType,
                    RedirectUris = { new Uri(Callback) },
                    Permissions =
                    {
                        Permissions.Endpoints.Authorization,
                        Permissions.Endpoints.Token,
                        Permissions.GrantTypes.AuthorizationCode,
                        Permissions.ResponseTypes.Code
                    }
                };
                if (allowRefresh)
                {
                    client.Permissions.Add(Permissions.GrantTypes.RefreshToken);
                }
                await applications.CreateAsync(client);
            }
        }
        catch
        {
            await app.DisposeAsync();
            certificate.Dispose();
            throw;
        }
    }

    private sealed record BrowserHost(WebApplication App, X509Certificate2 Certificate, HttpClient Browser, Guid UserId) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Browser.Dispose();
            try
            {
                await App.DisposeAsync();
            }
            finally
            {
                Certificate.Dispose();
            }
        }
    }

    private sealed class AccountLookupFailure : DbCommandInterceptor
    {
        private int armed;

        public void Arm() => Interlocked.Exchange(ref armed, 1);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM \"AspNetUsers\"", StringComparison.Ordinal) &&
                command.CommandText.Contains("\"NormalizedEmail\" =", StringComparison.Ordinal) &&
                Interlocked.Exchange(ref armed, 0) == 1)
            {
                throw new TimeoutException("Injected account lookup failure.");
            }
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TestConnectionVariable)))
            {
                Skip = $"Requires isolated PostgreSQL via {TestConnectionVariable}.";
            }
        }
    }

    private sealed class PostgresTheoryAttribute : TheoryAttribute
    {
        public PostgresTheoryAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TestConnectionVariable)))
            {
                Skip = $"Requires isolated PostgreSQL via {TestConnectionVariable}.";
            }
        }
    }
}
