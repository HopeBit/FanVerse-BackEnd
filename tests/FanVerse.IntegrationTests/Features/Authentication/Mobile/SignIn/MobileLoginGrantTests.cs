using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using FanVerse.Api.Features.Authentication.Mobile.SignIn;
using FanVerse.Api.Features.Authentication.OpenIddict;
using FanVerse.Api.Features.Organizations.Authorization;
using FanVerse.Application.Features.Authorization;
using FanVerse.Application.Features.Organizations;
using FanVerse.Infrastructure.Features.Authentication.AccountSessions;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Features.Organizations;
using FanVerse.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using OpenIddict.EntityFrameworkCore.Models;
using static FanVerse.IntegrationTests.Fixtures.HttpsTestApp;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace FanVerse.IntegrationTests.Features.Authentication.Mobile.SignIn;

public sealed class MobileLoginGrantTests
{
    private const string Grant = "urn:fanverse:grant-type:mobile-login";
    private const string Client = "fanverse-mobile";
    private const string Email = "grant-fixture@example.test";
    private const string Password = "Fixture!MobileGrant88";
    private const string OtherClient = "fanverse-other-fixture";

    [PostgresFact]
    public async Task CustomGrant_IssuesIndependentAuthorizationsAndSupportsProfileAndRevoke()
    {
        await using var host = await StartAsync();
        using var response = await LoginAsync(host.Client);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        var first = await ReadTokensAsync(response);
        var second = await ReadTokensAsync(await LoginAsync(host.Client));
        Assert.NotEqual(first.Refresh, second.Refresh);
        var profile = await ProfileAsync(host.Client, first.Access);
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
        Assert.Equal(host.UserId, (await profile.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("userId").GetGuid());
        using var staff = await GetBearerAsync(host.Client, "/__tests/staff", first.Access);
        Assert.Equal(HttpStatusCode.Forbidden, staff.StatusCode);

        using var scope = host.App.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(2, await db.Set<OpenIddictEntityFrameworkCoreAuthorization>().CountAsync());

        using var revoked = await RevokeAsync(host.Client, first.Refresh);
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ProfileAsync(host.Client, first.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ProfileAsync(host.Client, second.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await RefreshAsync(host.Client, first.Refresh)).StatusCode);
    }

    [PostgresFact]
    public async Task CustomGrant_RejectsWrongClientScopeAndCredentialWithoutCreatingAuthorization()
    {
        await using var host = await StartAsync();
        await AssertErrorAsync(await LoginAsync(host.Client, clientId: OtherClient), Errors.UnauthorizedClient);
        await AssertErrorAsync(await LoginAsync(host.Client, scope: "openid"), Errors.InvalidScope);
        using var wrong = await LoginAsync(host.Client, password: "wrong");
        var wrongError = await wrong.Content.ReadFromJsonAsync<JsonElement>();
        using var absent = await LoginAsync(host.Client, email: "absent@example.test");
        var absentError = await absent.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(Errors.InvalidGrant, wrongError.GetProperty("error").GetString());
        Assert.Equal(wrongError.GetProperty("error_description").GetString(), absentError.GetProperty("error_description").GetString());

        using var duplicate = await host.Client.PostAsync("/connect/token", new FormUrlEncodedContent(
            new KeyValuePair<string, string>[]
            {
                new("grant_type", Grant), new("client_id", Client), new("email", Email),
                new("password", Password), new("password", "wrong"), new("scope", "offline_access")
            }));
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        using var scope = host.App.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Empty(await db.Set<OpenIddictEntityFrameworkCoreAuthorization>().ToListAsync());
        Assert.Equal(1, await db.Users.Where(user => user.Id == host.UserId).Select(user => user.AccessFailedCount).SingleAsync());
    }

    [PostgresFact]
    public async Task CustomGrant_WhenDisabled_RejectsEvenRegisteredClient()
    {
        await using var host = await StartAsync(enabled: false);
        await AssertErrorAsync(await LoginAsync(host.Client), Errors.UnsupportedGrantType);
    }

    [PostgresFact]
    public async Task Refresh_WhenWrongClientOrReplay_ProtectsOnlyIntendedAuthorization()
    {
        await using var host = await StartAsync();
        var first = await ReadTokensAsync(await LoginAsync(host.Client));
        var independent = await ReadTokensAsync(await LoginAsync(host.Client));
        using var wrongRevocation = await RevokeAsync(host.Client, first.Refresh, clientId: OtherClient);
        Assert.True(wrongRevocation.StatusCode is HttpStatusCode.OK or HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.OK, (await ProfileAsync(host.Client, first.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await RefreshAsync(host.Client, first.Refresh, OtherClient)).StatusCode);
        var rotated = await ReadTokensAsync(await RefreshAsync(host.Client, first.Refresh));
        Assert.NotEqual(first.Refresh, rotated.Refresh);
        Assert.Equal(HttpStatusCode.BadRequest, (await RefreshAsync(host.Client, first.Refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ProfileAsync(host.Client, rotated.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ProfileAsync(host.Client, independent.Access)).StatusCode);
    }

    [PostgresFact]
    public async Task MobileAccess_WhenRoleChanges_DeniesProfileAndRefresh()
    {
        await using var host = await StartAsync();
        var tokens = await ReadTokensAsync(await LoginAsync(host.Client));
        await using (var scope = host.App.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByIdAsync(host.UserId.ToString());
            Assert.NotNull(user);
            Assert.True((await users.AddToRoleAsync(user, FanVerseRoles.PlatformAdmin)).Succeeded);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await ProfileAsync(host.Client, tokens.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await RefreshAsync(host.Client, tokens.Refresh)).StatusCode);
        await AssertErrorAsync(await LoginAsync(host.Client), Errors.InvalidGrant);
    }

    [PostgresFact]
    public async Task Login_WhenRateLimitOrLockoutTriggered_RejectsBeforeIssuingTokens()
    {
        await using var host = await StartAsync(accountLimit: 6);
        for (var i = 0; i < 5; i++)
        {
            await AssertErrorAsync(await LoginAsync(host.Client, password: "wrong"), Errors.InvalidGrant);
        }

        await AssertErrorAsync(await LoginAsync(host.Client), Errors.InvalidGrant);
        using var limited = await LoginAsync(host.Client, email: $" {Email.ToUpperInvariant()} ");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        await using var scope = host.App.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True(await users.IsLockedOutAsync((await users.FindByIdAsync(host.UserId.ToString()))!));
    }

    [PostgresFact]
    public async Task Login_WithoutOfflineAccess_IssuesRevocableAccessOnly()
    {
        await using var host = await StartAsync();
        using var response = await LoginAsync(host.Client, scope: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(body.TryGetProperty("refresh_token", out _));
        Assert.False(body.TryGetProperty("id_token", out _));
        var access = body.GetProperty("access_token").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await ProfileAsync(host.Client, access)).StatusCode);
        using var revoke = await RevokeAsync(host.Client, access, TokenTypeHints.AccessToken);
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ProfileAsync(host.Client, access)).StatusCode);
    }

    [PostgresFact]
    public async Task Login_WhenFormExceedsBodyLimit_RejectsWithoutCredentialWork()
    {
        await using var host = await StartAsync();
        using var oversized = await LoginAsync(host.Client, password: new string('x', 33000));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, oversized.StatusCode);
        using var invalid = await LoginAsync(host.Client, password: new string('x', 1025));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        await using var scope = host.App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0, await db.Users.Where(user => user.Id == host.UserId).Select(user => user.AccessFailedCount).SingleAsync());
        Assert.Empty(await db.Set<OpenIddictEntityFrameworkCoreAuthorization>().ToListAsync());
    }

    [PostgresFact]
    public async Task LoginAndRevocation_WhenTransportIsHttp_RejectBeforeProcessingCredentials()
    {
        await using var host = await StartAsync(includeHttp: true);
        using var insecure = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(host.HttpAddress!)
        };
        using var login = await LoginAsync(insecure, password: "wrong");
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
        using var revoke = await RevokeAsync(insecure, "fixture-invalid-token");
        Assert.Equal(HttpStatusCode.BadRequest, revoke.StatusCode);
        await using var scope = host.App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0, await db.Users.Where(user => user.Id == host.UserId).Select(user => user.AccessFailedCount).SingleAsync());
        Assert.Empty(await db.Set<OpenIddictEntityFrameworkCoreAuthorization>().ToListAsync());
    }

    [PostgresFact]
    public async Task Login_WhenAccountIsUnconfirmedLockedOrRequiresMfa_ReturnsGenericDenial()
    {
        await using var host = await StartAsync();
        await using var scope = host.App.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(host.UserId.ToString()))!;
        user.EmailConfirmed = false;
        Assert.True((await users.UpdateAsync(user)).Succeeded);
        await AssertErrorAsync(await LoginAsync(host.Client), Errors.InvalidGrant);
        user.EmailConfirmed = true;
        user.TwoFactorEnabled = true;
        Assert.True((await users.UpdateAsync(user)).Succeeded);
        await AssertErrorAsync(await LoginAsync(host.Client), Errors.InvalidGrant);
        user.TwoFactorEnabled = false;
        Assert.True((await users.UpdateAsync(user)).Succeeded);
        Assert.True((await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(5))).Succeeded);
        await AssertErrorAsync(await LoginAsync(host.Client), Errors.InvalidGrant);
        Assert.True((await users.SetLockoutEndDateAsync(user, null)).Succeeded);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(host.Client)).StatusCode);
    }

    [PostgresFact]
    public async Task ResetPassword_InvalidatesMobileGrantAndRequiresNewPassword()
    {
        await using var host = await StartAsync();
        var first = await ReadTokensAsync(await LoginAsync(host.Client));
        var second = await ReadTokensAsync(await LoginAsync(host.Client));
        const string newPassword = "Fixture!NewPassword77";
        await using (var scope = host.App.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByIdAsync(host.UserId.ToString()))!;
            var proof = await users.GeneratePasswordResetTokenAsync(user);
            var sessions = scope.ServiceProvider.GetRequiredService<AccountSessionStore>();
            var result = await sessions.ResetPasswordAsync(user.Id, proof, newPassword, CancellationToken.None);
            Assert.True(result.Result.Succeeded);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await ProfileAsync(host.Client, first.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await RefreshAsync(host.Client, second.Refresh)).StatusCode);
        await AssertErrorAsync(await LoginAsync(host.Client), Errors.InvalidGrant);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(host.Client, password: newPassword)).StatusCode);
    }

    [PostgresFact]
    public async Task Login_WhenResetCommitsBetweenVerificationAndAuthorization_RejectsStalePassword()
    {
        var pause = new HoldAuthorizationAccountLock();
        await using var host = await StartAsync(interceptor: pause);
        const string replacement = "Fixture!RacePassword42";
        pause.Arm();
        var staleLogin = LoginAsync(host.Client);
        try
        {
            await pause.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15));
            await using var scope = host.App.Services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByIdAsync(host.UserId.ToString()))!;
            var proof = await users.GeneratePasswordResetTokenAsync(user);
            var sessions = scope.ServiceProvider.GetRequiredService<AccountSessionStore>();
            var reset = await sessions.ResetPasswordAsync(user.Id, proof, replacement, CancellationToken.None);
            Assert.True(reset.Result.Succeeded);
        }
        finally
        {
            pause.Release.TrySetResult();
        }

        await AssertErrorAsync(await staleLogin.WaitAsync(TimeSpan.FromSeconds(15)), Errors.InvalidGrant);
        await using var verification = host.App.Services.CreateAsyncScope();
        var db = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Empty(await db.Set<OpenIddictEntityFrameworkCoreAuthorization>().ToListAsync());
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(host.Client, password: replacement)).StatusCode);
    }

    [PostgresFact]
    public async Task Login_ConcurrentSeparateAccounts_AllObtainOwnProfile()
    {
        await using var host = await StartAsync();
        var accounts = new Dictionary<string, Guid>();
        await using (var scope = host.App.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            for (var i = 0; i < 12; i++)
            {
                var email = $"parallel-{i}@example.test";
                var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
                Assert.True((await users.CreateAsync(user, Password)).Succeeded);
                accounts.Add(email, user.Id);
            }
        }

        await Task.WhenAll(accounts.Select(async account =>
        {
            var tokens = await ReadTokensAsync(await LoginAsync(host.Client, email: account.Key));
            using var profile = await ProfileAsync(host.Client, tokens.Access);
            Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
            Assert.Equal(account.Value, (await profile.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("userId").GetGuid());
        }));
    }

    [PostgresFact]
    public async Task LogoutAll_WithMobileGrantAndCorrectPassword_RevokesNewAndLegacySessions()
    {
        await using var host = await StartAsync(legacyEnabled: true);
        var first = await ReadTokensAsync(await LoginAsync(host.Client));
        var second = await ReadTokensAsync(await LoginAsync(host.Client));
        using var legacy = await host.Client.PostAsJsonAsync("/v1/auth/sessions", new { email = Email, password = Password });
        Assert.Equal(HttpStatusCode.Created, legacy.StatusCode);
        var legacyAccess = (await legacy.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;

        using var denied = await ConfirmLogoutAllAsync(host.Client, first.Access, "wrong");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ProfileAsync(host.Client, second.Access)).StatusCode);
        using var logout = await ConfirmLogoutAllAsync(host.Client, first.Access, Password);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ProfileAsync(host.Client, first.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ProfileAsync(host.Client, second.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ProfileAsync(host.Client, legacyAccess)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await RefreshAsync(host.Client, second.Refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(host.Client)).StatusCode);
    }

    [PostgresFact]
    public async Task Refresh_ConcurrentRequestsAndLogout_CloseTheEntireGrant()
    {
        await using var host = await StartAsync();
        var first = await ReadTokensAsync(await LoginAsync(host.Client));
        var other = await ReadTokensAsync(await LoginAsync(host.Client));
        var results = await Task.WhenAll(RefreshAsync(host.Client, first.Refresh), RefreshAsync(host.Client, first.Refresh));
        var successful = results.Where(result => result.StatusCode == HttpStatusCode.OK).ToArray();
        Assert.Single(successful);
        var successor = await ReadTokensAsync(successful[0]);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ProfileAsync(host.Client, successor.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ProfileAsync(host.Client, other.Access)).StatusCode);

        var racing = await Task.WhenAll(RefreshAsync(host.Client, other.Refresh), RevokeAsync(host.Client, other.Refresh));
        Assert.Equal(HttpStatusCode.OK, racing[1].StatusCode);
        if (racing[0].StatusCode == HttpStatusCode.OK)
        {
            var rotated = await ReadTokensAsync(racing[0]);
            Assert.Equal(HttpStatusCode.Unauthorized, (await ProfileAsync(host.Client, rotated.Access)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await ProfileAsync(host.Client, other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await RefreshAsync(host.Client, other.Refresh)).StatusCode);
    }

    private static async Task<Host> StartAsync(bool enabled = true, int accountLimit = 10,
        bool legacyEnabled = false, bool includeHttp = false, IInterceptor? interceptor = null)
    {
        var certificate = CreateCertificate();
        var builder = CreateBuilder(certificate, "fanverse_mobile_grant_test", interceptor, configure: configuration =>
        {
            configuration["Auth:Mobile:OpenIddictEnabled"] = enabled.ToString();
            configuration["Auth:Mobile:LoginAttemptsPerAccount"] = accountLimit.ToString(System.Globalization.CultureInfo.InvariantCulture);
            configuration["Auth:WebClientIds:0"] = OtherClient;
            configuration["Auth:Mobile:IssuanceEnabled"] = legacyEnabled.ToString();
            configuration["Auth:Mobile:ValidationEnabled"] = legacyEnabled.ToString();
        });
        builder.Services.AddScoped<IOrganizationMembershipStore, OrganizationMembershipStore>();
        builder.Services.AddOrganizationAuthorization();
        if (includeHttp)
        {
            builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));
        }
        var app = builder.Build();
        Guid userId;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.EnsureCreatedAsync();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(FanVerseRoles.PlatformAdmin))).Succeeded);
            var user = new ApplicationUser { UserName = Email, Email = Email, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(user, Password)).Succeeded);
            userId = user.Id;
            var applications = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            await applications.CreateAsync(new OpenIddictApplicationDescriptor
            {
                ClientId = OtherClient,
                ClientType = ClientTypes.Public,
                ApplicationType = ApplicationTypes.Native,
                Permissions = { Permissions.Endpoints.Token, Permissions.Endpoints.Revocation,
                    Permissions.GrantTypes.RefreshToken, Permissions.Prefixes.GrantType + Grant }
            });
        }

        await MobileClientRegistration.RegisterAsync(app.Services);
        await MobileClientRegistration.RegisterAsync(app.Services);
        app.UseStrictTokenTransport();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();
        app.MapControllers();
        app.MapGet("/__tests/staff", () => Results.NoContent()).RequireAuthorization(OrganizationAuthorizationExtensions.StaffWebPolicy);
        await app.StartAsync();
        var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses;
        var https = addresses.Single(address => address.StartsWith("https://", StringComparison.Ordinal));
        var http = addresses.SingleOrDefault(address => address.StartsWith("http://", StringComparison.Ordinal));
        return new Host(app, certificate, CreateClient(https, certificate, useCookies: false), userId, http);
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email = Email,
        string password = Password, string clientId = Client, string? scope = "offline_access")
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = Grant,
            ["client_id"] = clientId,
            ["email"] = email,
            ["password"] = password
        };
        if (scope is not null)
        {
            form["scope"] = scope;
        }

        return client.PostAsync("/connect/token", new FormUrlEncodedContent(form));
    }

    private static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string refresh, string clientId = Client) =>
        client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = clientId,
            ["refresh_token"] = refresh
        }));

    private static Task<HttpResponseMessage> RevokeAsync(HttpClient client, string token,
        string hint = TokenTypeHints.RefreshToken, string clientId = Client) =>
        client.PostAsync("/connect/revoke", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["token"] = token,
            ["token_type_hint"] = hint
        }));

    private static Task<HttpResponseMessage> ProfileAsync(HttpClient client, string access) => GetBearerAsync(client, "/v1/me", access);

    private static async Task<HttpResponseMessage> ConfirmLogoutAllAsync(HttpClient client, string access, string password)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/sessions/revoke-all")
        {
            Content = JsonContent.Create(new { password })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> GetBearerAsync(HttpClient client, string path, string access)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        return await client.SendAsync(request);
    }

    private static async Task<(string Access, string Refresh)> ReadTokensAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Bearer", body.GetProperty("token_type").GetString(), ignoreCase: true);
            Assert.InRange(body.GetProperty("expires_in").GetInt32(), 1, 900);
            Assert.False(body.TryGetProperty("id_token", out _));
            return (body.GetProperty("access_token").GetString()!, body.GetProperty("refresh_token").GetString()!);
        }
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, string expected)
    {
        using (response)
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(expected, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
        }
    }

    private sealed record Host(WebApplication App, X509Certificate2 Certificate, HttpClient Client, Guid UserId, string? HttpAddress) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            try
            {
                // Each fixture uses a unique database; the disposable PostgreSQL service owns cleanup.
                await App.DisposeAsync();
            }
            finally
            {
                Certificate.Dispose();
            }
        }
    }

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TestConnectionVariable)))
            {
                Skip = "Set FANVERSE_AUTH_TEST_CONNECTION to an isolated PostgreSQL test server.";
            }
        }
    }

    private sealed class HoldAuthorizationAccountLock : DbCommandInterceptor
    {
        private int remaining;
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Arm() => Volatile.Write(ref remaining, 2);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM \"AspNetUsers\"", StringComparison.Ordinal) &&
                command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal) &&
                Interlocked.Decrement(ref remaining) == 0)
            {
                Reached.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken);
            }

            return result;
        }
    }
}
