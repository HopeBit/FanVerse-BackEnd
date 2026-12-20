using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using FanVerse.Infrastructure.Features.Authentication.OpenIddict.Sessions;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Persistence;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using OpenIddict.Abstractions;
using OpenIddict.EntityFrameworkCore.Models;
using OpenIddict.Server;
using static FanVerse.IntegrationTests.Fixtures.HttpsTestApp;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace FanVerse.IntegrationTests.Features.Authentication.Browser.Sessions;

public sealed class RefreshTokenTests
{
    private const string ClientId = "refresh-test";
    private const string OtherClientId = "other-refresh-test";
    private const string CodeOnlyClientId = "code-only-test";
    private const string Callback = "http://127.0.0.1:7777/callback";
    private const string Email = "refresh-user@example.test";
    private const string AntiforgeryField = "__RequestVerificationToken";
    private readonly string password = CreatePassword();

    [PostgresFact]
    public async Task Authorize_WithUnregisteredRedirect_RejectsWithoutRedirecting()
    {
        using var certificate = CreateCertificate();
        await using var app = CreateApp(certificate, new TestClock());
        await SeedAsync(app.Services);
        await app.StartAsync();

        using var browser = CreateClient(GetAddress(app), certificate, useCookies: true);
        await SignInAsync(browser);
        var (url, _, _) = CreateAuthorizationRequest(Scopes.OpenId, ClientId, "https://unregistered.example.test/callback");
        using var response = await browser.GetAsync(url);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [PostgresFact]
    public async Task Exchange_WhenPkceVerifierIsMissingOrWrong_RejectsTheCode()
    {
        using var certificate = CreateCertificate();
        await using var app = CreateApp(certificate, new TestClock());
        await SeedAsync(app.Services);
        await app.StartAsync();

        var address = GetAddress(app);
        using var browser = CreateClient(address, certificate, useCookies: true);
        using var api = CreateClient(address, certificate, useCookies: false);
        await SignInAsync(browser);

        var missingVerifier = await IssueCodeAsync(browser, Scopes.OpenId, ClientId);
        Assert.Null(missingVerifier.Error);
        Assert.NotNull(missingVerifier.Value);
        using var missing = await PostAsync(api, "/connect/token", new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = ClientId,
            ["redirect_uri"] = Callback,
            ["code"] = missingVerifier.Value
        });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        var missingBody = await missing.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(Errors.InvalidRequest, missingBody.GetProperty("error").GetString());
        AssertNoTokens(missingBody);

        var wrongVerifier = await IssueCodeAsync(browser, Scopes.OpenId, ClientId);
        using var wrong = await ExchangeCodeAsync(api,
            (wrongVerifier.Value, wrongVerifier.Error, WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32))));
        await AssertInvalidGrantAsync(wrong);

        var valid = await IssueTokensAsync(browser, api, Scopes.OpenId);
        Assert.Equal(HttpStatusCode.OK, await GetProfileStatusAsync(api, valid));
    }

    [PostgresFact]
    public async Task Refresh_RotatesOnce_AndRejectsReplayedOrIneligibleGrants()
    {
        using var certificate = CreateCertificate();
        var race = new DatabaseWriteRace(IsRefreshRedemption);
        var clock = new TestClock();
        await using var app = CreateApp(certificate, clock, race);
        var userId = await SeedAsync(app.Services);
        await app.StartAsync();

        var address = GetAddress(app);
        using var browser = CreateClient(address, certificate, useCookies: true);
        using var api = CreateClient(address, certificate, useCookies: false);
        var discovery = await api.GetFromJsonAsync<JsonElement>("/.well-known/openid-configuration");
        Assert.Contains(GrantTypes.RefreshToken,
            discovery.GetProperty("grant_types_supported").EnumerateArray().Select(grant => grant.GetString()));
        await SignInAsync(browser);

        var unauthorized = CreateAuthorizationRequest("openid offline_access", CodeOnlyClientId);
        using var denied = await browser.GetAsync(unauthorized.Url);
        Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
        Assert.Null(denied.Headers.Location);
        var plain = await IssueTokensAsync(browser, api, "openid");
        Assert.False(plain.TryGetProperty("refresh_token", out _));

        var initial = await IssueTokensAsync(browser, api, "openid offline_access");
        var originalState = await ReadRefreshStateAsync(app.Services);
        var originalRefresh = initial.GetProperty("refresh_token").GetString()!;
        using var malformed = await RefreshAsync(api, "invalid-token");
        await AssertInvalidGrantAsync(malformed);
        using var wrongClient = await RefreshAsync(api, originalRefresh, OtherClientId);
        await AssertInvalidGrantAsync(wrongClient);
        using var expandedScope = await RefreshAsync(api, originalRefresh, scope: "profile");
        Assert.Equal(HttpStatusCode.BadRequest, expandedScope.StatusCode);

        clock.Offset = TimeSpan.FromSeconds(10);
        using var rotation = await RefreshAsync(api, originalRefresh);
        Assert.Equal(HttpStatusCode.OK, rotation.StatusCode);
        var rotated = await rotation.Content.ReadFromJsonAsync<JsonElement>();
        var replacement = rotated.GetProperty("refresh_token").GetString()!;
        Assert.True(replacement != originalRefresh);
        Assert.Equal(1, await CountRefreshDeadlinesAsync(app.Services));

        using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/v1/me");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", rotated.GetProperty("access_token").GetString());
        using var me = await api.SendAsync(meRequest);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal(userId, (await me.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("userId").GetGuid());

        using var wrongClientReplay = await RefreshAsync(api, originalRefresh, OtherClientId);
        await AssertInvalidGrantAsync(wrongClientReplay);
        await AssertGrantStatusAsync(app.Services, originalState.AuthorizationId, Statuses.Valid);
        using var current = await RefreshAsync(api, replacement);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        var latest = (await current.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refresh_token").GetString()!;

        using var replay = await RefreshAsync(api, originalRefresh);
        await AssertInvalidGrantAsync(replay);
        await AssertGrantStatusAsync(app.Services, originalState.AuthorizationId, Statuses.Revoked);
        using var afterReplay = await RefreshAsync(api, latest);
        await AssertInvalidGrantAsync(afterReplay);

        var concurrentToken = (await IssueTokensAsync(browser, api, "openid offline_access")).GetProperty("refresh_token").GetString()!;
        var concurrentState = await ReadRefreshStateAsync(app.Services, onlyActive: true);
        var independent = (await IssueTokensAsync(browser, api, "openid offline_access")).GetProperty("refresh_token").GetString()!;
        var independentState = await ReadRefreshStateAsync(app.Services, onlyActive: true,
            excludedAuthorizationId: concurrentState.AuthorizationId);
        race.Arm();
        var responses = await Task.WhenAll(RefreshAsync(api, concurrentToken), RefreshAsync(api, concurrentToken));
        using var first = responses[0];
        using var second = responses[1];
        var winner = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        await AssertInvalidGrantAsync(Assert.Single(responses, response => response != winner));
        Assert.Equal(1, race.Conflicts);
        await AssertGrantStatusAsync(app.Services, concurrentState.AuthorizationId, Statuses.Revoked);
        await AssertGrantStatusAsync(app.Services, independentState.AuthorizationId, Statuses.Valid);
        var concurrentSuccessor = (await winner.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refresh_token").GetString()!;
        using var afterConcurrentReplay = await RefreshAsync(api, concurrentSuccessor);
        await AssertInvalidGrantAsync(afterConcurrentReplay);

        using var independentRotation = await RefreshAsync(api, independent);
        Assert.Equal(HttpStatusCode.OK, independentRotation.StatusCode);
        var independentSuccessor = (await independentRotation.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refresh_token").GetString()!;

        var expiring = (await IssueTokensAsync(browser, api, "openid offline_access")).GetProperty("refresh_token").GetString()!;
        using (var scope = app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByIdAsync(userId.ToString());
            Assert.NotNull(user);
            Assert.True((await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(10))).Succeeded);
            using var lockedOut = await RefreshAsync(api, independentSuccessor);
            await AssertInvalidGrantAsync(lockedOut);
            Assert.True((await users.SetLockoutEndDateAsync(user, null)).Succeeded);
        }

        clock.Offset = TimeSpan.FromDays(14) + TimeSpan.FromMinutes(1);
        using var expired = await RefreshAsync(api, expiring);
        await AssertInvalidGrantAsync(expired);
        clock.Offset = TimeSpan.FromSeconds(10);

        using (var scope = app.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByIdAsync(userId.ToString());
            Assert.NotNull(user);
            Assert.True((await users.UpdateSecurityStampAsync(user)).Succeeded);
        }

        using var changedStamp = await RefreshAsync(api, independentSuccessor);
        await AssertInvalidGrantAsync(changedStamp);
    }

    [PostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Refresh_WhenRedemptionWriteFails_DoesNotRevokeGrant(bool failAfterWrite)
    {
        using var certificate = CreateCertificate();
        var fault = new RedemptionWriteFault(failAfterWrite);
        await using var app = CreateApp(certificate, new TestClock(), fault, saveAfterFailedRefresh: true);
        await SeedAsync(app.Services);
        await app.StartAsync();

        var address = GetAddress(app);
        using var browser = CreateClient(address, certificate, useCookies: true);
        using var api = CreateClient(address, certificate, useCookies: false);
        await SignInAsync(browser);
        var tokens = await IssueTokensAsync(browser, api, "openid offline_access");
        var refreshToken = tokens.GetProperty("refresh_token").GetString()!;

        using var failure = await RefreshAsync(api, refreshToken);
        Assert.True(fault.Triggered);
        var persisted = await ReadRefreshStateAsync(app.Services);
        var error = await failure.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Multiple(
            () => Assert.Equal(Statuses.Valid, persisted.AuthorizationStatus),
            () => Assert.Equal(failAfterWrite ? Statuses.Redeemed : Statuses.Valid, persisted.TokenStatus),
            () => Assert.Equal(failAfterWrite, persisted.RedemptionDate.HasValue),
            () => Assert.Equal(HttpStatusCode.InternalServerError, failure.StatusCode),
            () => Assert.Equal(Errors.ServerError, error.GetProperty("error").GetString()),
            () => AssertNoTokens(error));

        if (!failAfterWrite)
        {
            using var retry = await RefreshAsync(api, refreshToken);
            Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        }
    }

    [PostgresTheory]
    [InlineData("openid", "delete")]
    [InlineData("openid offline_access", "delete")]
    [InlineData("openid", "lockout")]
    [InlineData("openid offline_access", "lockout")]
    [InlineData("openid", "stamp")]
    [InlineData("openid offline_access", "stamp")]
    [InlineData("openid", "password-change")]
    [InlineData("openid offline_access", "password-change")]
    [InlineData("openid", "password-reset")]
    [InlineData("openid offline_access", "password-reset")]
    public async Task Exchange_WhenAccountChangesAfterCodeIssuance_RejectsGrant(string scopes, string change)
    {
        using var certificate = CreateCertificate();
        await using var app = CreateApp(certificate, new TestClock());
        var userId = await SeedAsync(app.Services);
        await app.StartAsync();

        var address = GetAddress(app);
        using var browser = CreateClient(address, certificate, useCookies: true);
        using var api = CreateClient(address, certificate, useCookies: false);
        await SignInAsync(browser);
        var code = await IssueCodeAsync(browser, scopes);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByIdAsync(userId.ToString());
            Assert.NotNull(user);
            var replacementPassword = CreatePassword();
            var result = change switch
            {
                "delete" => await users.DeleteAsync(user),
                "lockout" => await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(10)),
                "stamp" => await users.UpdateSecurityStampAsync(user),
                "password-change" => await users.ChangePasswordAsync(user, password, replacementPassword),
                "password-reset" => await users.ResetPasswordAsync(user,
                    await users.GeneratePasswordResetTokenAsync(user), replacementPassword),
                _ => throw new ArgumentOutOfRangeException(nameof(change))
            };
            Assert.True(result.Succeeded);
        }

        using var exchange = await ExchangeCodeAsync(api, code);
        await AssertInvalidGrantAsync(exchange);
    }

    [PostgresTheory]
    [InlineData("openid")]
    [InlineData("openid offline_access")]
    public async Task Authorize_WhenBrowserStampIsStale_ClearsCookieAndRequestsSignIn(string scopes)
    {
        using var certificate = CreateCertificate();
        await using var app = CreateApp(certificate, new TestClock());
        var userId = await SeedAsync(app.Services);
        await app.StartAsync();

        using var browser = CreateClient(GetAddress(app), certificate, useCookies: true);
        await SignInAsync(browser);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByIdAsync(userId.ToString());
            Assert.NotNull(user);
            Assert.True((await users.UpdateSecurityStampAsync(user)).Succeeded);
        }

        var (url, _, _) = CreateAuthorizationRequest(scopes, ClientId);
        using var response = await browser.GetAsync(url);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account/login", response.Headers.Location!.AbsolutePath, ignoreCase: true);
        Assert.False(QueryHelpers.ParseQuery(response.Headers.Location.Query).ContainsKey(Parameters.Code));
        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var cookies));
        Assert.Contains(cookies, cookie => cookie.StartsWith(".AspNetCore.Identity.Application=;", StringComparison.Ordinal));
    }

    [PostgresFact]
    public async Task Revoke_WhenTwoRequestsTargetTheSameGrant_BothConfirmRevocation()
    {
        using var certificate = CreateCertificate();
        var race = new DatabaseWriteRace(IsGrantRevocation);
        await using var app = CreateApp(certificate, new TestClock(), race);
        var userId = await SeedAsync(app.Services);
        await using var scope = app.Services.CreateAsyncScope();
        var authorizations = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();
        var grant = await authorizations.CreateAsync(new OpenIddictAuthorizationDescriptor
        {
            Subject = userId.ToString(),
            Status = Statuses.Valid,
            Type = AuthorizationTypes.AdHoc
        });
        var authorizationId = (await authorizations.GetIdAsync(grant))!;
        var store = scope.ServiceProvider.GetRequiredService<RefreshTokenStore>();

        race.Arm();
        var results = await Task.WhenAll(
            store.RevokeAuthorizationAsync(authorizationId, CancellationToken.None).AsTask(),
            store.RevokeAuthorizationAsync(authorizationId, CancellationToken.None).AsTask());

        Assert.All(results, result => Assert.True(result));
        Assert.Equal(1, race.Conflicts);
        Assert.True(await store.RevokeAuthorizationAsync(authorizationId, CancellationToken.None));
        await AssertGrantStatusAsync(app.Services, authorizationId, Statuses.Revoked);
    }

    [PostgresFact]
    public async Task Revoke_WhenDatabaseWriteFails_ReportsFailureAndLeavesGrantUsable()
    {
        using var certificate = CreateCertificate();
        var fault = new RevocationWriteFault();
        await using var app = CreateApp(certificate, new TestClock(), fault);
        await SeedAsync(app.Services);
        await app.StartAsync();
        using var browser = CreateClient(GetAddress(app), certificate, useCookies: true);
        using var api = CreateClient(GetAddress(app), certificate, useCookies: false);
        await SignInAsync(browser);
        var tokens = await IssueTokensAsync(browser, api, "openid offline_access");

        using var response = await RevokeAsync(api, tokens.GetProperty("refresh_token").GetString()!);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(Errors.ServerError, body.GetProperty("error").GetString());
        Assert.True(fault.Triggered);
        Assert.Equal(HttpStatusCode.OK, await GetProfileStatusAsync(api, tokens));
    }

    [PostgresTheory]
    [InlineData("refresh_token", false)]
    [InlineData("refresh_token", true)]
    [InlineData("access_token", false)]
    public async Task Revoke_ClosesOnlyThePresentedGrant(string tokenName, bool rotateBeforeRevocation)
    {
        using var certificate = CreateCertificate();
        await using var app = CreateApp(certificate, new TestClock());
        await SeedAsync(app.Services);
        await app.StartAsync();
        using var browser = CreateClient(GetAddress(app), certificate, useCookies: true);
        using var api = CreateClient(GetAddress(app), certificate, useCookies: false);
        await SignInAsync(browser);
        var accessOnly = tokenName == "access_token";
        var owner = accessOnly ? CodeOnlyClientId : ClientId;
        var issued = await IssueTokensAsync(browser, api, accessOnly ? "openid" : "openid offline_access", owner);
        var presentedToken = issued.GetProperty(tokenName).GetString()!;
        var independent = await IssueTokensAsync(browser, api, "openid offline_access");
        var active = issued;
        if (rotateBeforeRevocation)
        {
            using var refresh = await RefreshAsync(api, presentedToken);
            Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
            active = await refresh.Content.ReadFromJsonAsync<JsonElement>();
        }

        using var wrongClient = await RevokeAsync(api, presentedToken, OtherClientId);
        Assert.Equal(HttpStatusCode.OK, wrongClient.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await GetProfileStatusAsync(api, active));
        if (rotateBeforeRevocation)
        {
            // Check that the request from the wrong client did not revoke the rotated refresh token.
            using var refresh = await RefreshAsync(api, active.GetProperty("refresh_token").GetString()!);
            Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
            active = await refresh.Content.ReadFromJsonAsync<JsonElement>();
        }

        using var revoked = await RevokeAsync(api, presentedToken, owner);
        using var repeated = await RevokeAsync(api, presentedToken, owner);
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetProfileStatusAsync(api, issued));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetProfileStatusAsync(api, active));
        if (!accessOnly)
        {
            using var denied = await RefreshAsync(api, active.GetProperty("refresh_token").GetString()!);
            await AssertInvalidGrantAsync(denied);
        }

        Assert.Equal(HttpStatusCode.OK, await GetProfileStatusAsync(api, independent));
        using var independentRefresh = await RefreshAsync(api, independent.GetProperty("refresh_token").GetString()!);
        Assert.Equal(HttpStatusCode.OK, independentRefresh.StatusCode);
    }

    [PostgresFact]
    public async Task Revoke_WhenRefreshIsInFlight_InvalidatesAnySuccessorTokens()
    {
        using var certificate = CreateCertificate();
        var pause = new PausedRedemption();
        await using var app = CreateApp(certificate, new TestClock(), pause);
        await SeedAsync(app.Services);
        await app.StartAsync();
        using var browser = CreateClient(GetAddress(app), certificate, useCookies: true);
        using var api = CreateClient(GetAddress(app), certificate, useCookies: false);
        await SignInAsync(browser);
        var issued = await IssueTokensAsync(browser, api, "openid offline_access");

        var refresh = RefreshAsync(api, issued.GetProperty("refresh_token").GetString()!);
        try
        {
            await pause.WaitForRedemptionAsync();
            using var revoked = await RevokeAsync(api, issued.GetProperty("access_token").GetString()!);
            Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        }
        finally
        {
            pause.Resume();
        }

        using var response = await refresh;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rotated = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.Unauthorized, await GetProfileStatusAsync(api, rotated));
        using var denied = await RefreshAsync(api, rotated.GetProperty("refresh_token").GetString()!);
        await AssertInvalidGrantAsync(denied);
    }

    [PostgresFact]
    public async Task Profile_WhenGrantStatusChangesOutsideTheApi_UsesCommittedDatabaseState()
    {
        using var certificate = CreateCertificate();
        var probe = new GrantQueryProbe();
        await using var app = CreateApp(certificate, new TestClock(), probe);
        await SeedAsync(app.Services);
        await app.StartAsync();
        using var browser = CreateClient(GetAddress(app), certificate, useCookies: true);
        using var api = CreateClient(GetAddress(app), certificate, useCookies: false);
        await SignInAsync(browser);
        var issued = await IssueTokensAsync(browser, api, "openid offline_access");
        var grant = await ReadRefreshStateAsync(app.Services);

        var before = probe.Reads;
        Assert.Equal(HttpStatusCode.OK, await GetProfileStatusAsync(api, issued));
        Assert.Equal(before + 1, probe.Reads);

        probe.FailReads = true;
        Assert.Equal(HttpStatusCode.InternalServerError, await GetProfileStatusAsync(api, issued));
        probe.FailReads = false;

        // Update the grant without notifying OpenIddict, as a separate API process would.
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var updated = await db.Set<OpenIddictEntityFrameworkCoreAuthorization>()
            .Where(authorization => authorization.Id == grant.AuthorizationId)
            .ExecuteUpdateAsync(properties => properties.SetProperty(authorization => authorization.Status, Statuses.Revoked));
        Assert.Equal(1, updated);
        Assert.Equal(HttpStatusCode.Unauthorized, await GetProfileStatusAsync(api, issued));
        using var denied = await RefreshAsync(api, issued.GetProperty("refresh_token").GetString()!);
        await AssertInvalidGrantAsync(denied);
    }

    [PostgresFact]
    public async Task Replay_WhenGrantRevocationFails_RejectsAndLogsTheFailureWithoutCredentials()
    {
        using var certificate = CreateCertificate();
        var fault = new RevocationWriteFault();
        using var logs = new AuthenticationLogCapture();
        await using var app = CreateApp(certificate, new TestClock(), fault, logs: logs);
        var userId = await SeedAsync(app.Services);
        await app.StartAsync();

        var address = GetAddress(app);
        using var browser = CreateClient(address, certificate, useCookies: true);
        using var api = CreateClient(address, certificate, useCookies: false);
        await SignInAsync(browser);
        var code = await IssueCodeAsync(browser, "openid offline_access");
        using var exchange = await ExchangeCodeAsync(api, code);
        Assert.Equal(HttpStatusCode.OK, exchange.StatusCode);
        var tokens = await exchange.Content.ReadFromJsonAsync<JsonElement>();
        var refreshToken = tokens.GetProperty("refresh_token").GetString()!;
        var grant = await ReadRefreshStateAsync(app.Services);
        using var rotation = await RefreshAsync(api, refreshToken);
        Assert.Equal(HttpStatusCode.OK, rotation.StatusCode);

        using var replay = await RefreshAsync(api, refreshToken);
        await AssertInvalidGrantAsync(replay);
        await AssertGrantStatusAsync(app.Services, grant.AuthorizationId, Statuses.Valid);
        Assert.True(fault.Triggered);

        await using var scope = app.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(userId.ToString());
        Assert.NotNull(user);
        var stamp = await users.GetSecurityStampAsync(user);
        var secrets = new[]
        {
            refreshToken, tokens.GetProperty("access_token").GetString()!, tokens.GetProperty("id_token").GetString()!,
            code.Value!, code.Verifier, stamp, password
        };
        Assert.False(logs.Events.Any(entry => secrets.Any(secret => entry.Message.Contains(secret, StringComparison.Ordinal))),
            "Authentication logs contained credential material.");
        Assert.Contains(logs.Events, entry => entry.Level == LogLevel.Warning &&
            entry.Message.Contains("Refresh token reuse detected", StringComparison.Ordinal));
        Assert.Contains(logs.Events, entry => entry.Level == LogLevel.Error &&
            entry.Message.Contains("Authorization revocation could not be confirmed", StringComparison.Ordinal));
    }

    [PostgresFact]
    public async Task ExchangeAndRefresh_KeepSecurityStampOutOfAccessAndIdentityTokens()
    {
        using var certificate = CreateCertificate();
        await using var app = CreateApp(certificate, new TestClock());
        await SeedAsync(app.Services);
        await app.StartAsync();

        var address = GetAddress(app);
        using var browser = CreateClient(address, certificate, useCookies: true);
        using var api = CreateClient(address, certificate, useCookies: false);
        await SignInAsync(browser);

        var plain = await IssueTokensAsync(browser, api, "openid");
        await AssertStampIsPrivateAsync(plain, certificate);
        var offline = await IssueTokensAsync(browser, api, "openid offline_access");
        await AssertStampIsPrivateAsync(offline, certificate);

        using var rotation = await RefreshAsync(api, offline.GetProperty("refresh_token").GetString()!);
        Assert.Equal(HttpStatusCode.OK, rotation.StatusCode);
        await AssertStampIsPrivateAsync(await rotation.Content.ReadFromJsonAsync<JsonElement>(), certificate);
    }

    private static async Task AssertStampIsPrivateAsync(JsonElement tokens, X509Certificate2 certificate)
    {
        var key = new X509SecurityKey(certificate);
        var handler = new JsonWebTokenHandler();
        foreach (var (property, audience) in new[] { ("access_token", "fanverse-api"), ("id_token", ClientId) })
        {
            var result = await handler.ValidateTokenAsync(tokens.GetProperty(property).GetString(), new TokenValidationParameters
            {
                ValidIssuer = "https://localhost/",
                ValidAudience = audience,
                IssuerSigningKey = key,
                TokenDecryptionKey = key
            });
            Assert.True(result.IsValid, $"Validation failed for {property}.");
            Assert.False(result.ClaimsIdentity.Claims.Any(claim => claim.Type == "fanverse_security_stamp"),
                $"{property} contains an internal account claim.");
        }
    }

    private static WebApplication CreateApp(
        X509Certificate2 certificate, TestClock clock, IInterceptor? interceptor = null,
        bool saveAfterFailedRefresh = false, ILoggerProvider? logs = null)
    {
        var builder = CreateBuilder(certificate, "fanverse_auth_test", interceptor);
        if (logs is not null)
        {
            builder.Logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs);
        }

        builder.Services.AddOpenIddict().AddServer(options =>
        {
            options.Configure(server => server.TimeProvider = clock);
            if (saveAfterFailedRefresh)
            {
                options.AddEventHandler<ApplyTokenResponseContext>(handler => handler
                    .UseInlineHandler(SaveAfterFailedRefreshAsync)
                    .SetOrder(int.MinValue));
            }
        });

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        return app;
    }

    private static async ValueTask SaveAfterFailedRefreshAsync(ApplyTokenResponseContext context)
    {
        if (string.IsNullOrEmpty(context.Error) || context.Request?.IsRefreshTokenGrantType() != true)
        {
            return;
        }

        var request = context.Transaction.GetHttpRequest()!;
        var db = request.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
        await db.SaveChangesAsync(context.CancellationToken);
    }

    private async Task<Guid> SeedAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.True(await db.Database.EnsureCreatedAsync());
        var user = new ApplicationUser { UserName = Email, Email = Email };
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True((await users.CreateAsync(user, password)).Succeeded);

        var clients = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        foreach (var clientId in new[] { ClientId, OtherClientId, CodeOnlyClientId })
        {
            var descriptor = new OpenIddictApplicationDescriptor
            {
                ClientId = clientId,
                ApplicationType = ApplicationTypes.Native,
                ClientType = ClientTypes.Public,
                ConsentType = ConsentTypes.Implicit,
                RedirectUris = { new Uri(Callback) },
                Permissions =
                {
                    Permissions.Endpoints.Authorization,
                    Permissions.Endpoints.Token,
                    Permissions.Endpoints.Revocation,
                    Permissions.GrantTypes.AuthorizationCode,
                    Permissions.ResponseTypes.Code
                }
            };
            if (clientId != CodeOnlyClientId)
            {
                descriptor.Permissions.Add(Permissions.GrantTypes.RefreshToken);
            }

            await clients.CreateAsync(descriptor);
        }

        return user.Id;
    }

    private async Task SignInAsync(HttpClient browser)
    {
        var path = QueryHelpers.AddQueryString("/account/login", "returnUrl", "/connect/authorize");
        using var loginPage = await browser.GetAsync(path);
        var fields = await ReadHiddenFieldsAsync(loginPage);
        fields["email"] = Email;
        fields["password"] = password;
        var antiforgery = fields[AntiforgeryField];
        fields.Remove(AntiforgeryField);
        using var unprotected = await PostAsync(browser, "/account/login", fields);
        Assert.Equal(HttpStatusCode.BadRequest, unprotected.StatusCode);
        fields[AntiforgeryField] = antiforgery;
        using var response = await PostAsync(browser, "/account/login", fields);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static async Task<JsonElement> IssueTokensAsync(
        HttpClient browser, HttpClient api, string scopes, string clientId = ClientId)
    {
        var code = await IssueCodeAsync(browser, scopes, clientId);
        using var result = await ExchangeCodeAsync(api, code, clientId);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        return await result.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Task<HttpResponseMessage> ExchangeCodeAsync(
        HttpClient api, (string? Value, string? Error, string Verifier) code, string clientId = ClientId)
    {
        Assert.True(string.IsNullOrEmpty(code.Error));
        Assert.False(string.IsNullOrEmpty(code.Value));
        return PostAsync(api, "/connect/token", new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = clientId,
            ["redirect_uri"] = Callback,
            ["code"] = code.Value!,
            ["code_verifier"] = code.Verifier
        });
    }

    private static async Task<(string? Value, string? Error, string Verifier)> IssueCodeAsync(
        HttpClient browser, string scopes, string clientId = ClientId)
    {
        var (url, state, verifier) = CreateAuthorizationRequest(scopes, clientId);
        using var authorization = await browser.GetAsync(url);
        Assert.Equal(HttpStatusCode.Redirect, authorization.StatusCode);
        var callback = authorization.Headers.Location!;
        Assert.Equal(Callback, callback.GetLeftPart(UriPartial.Path));
        var query = QueryHelpers.ParseQuery(callback.Query);
        Assert.Equal(state, query["state"].ToString());
        return (query.GetValueOrDefault("code").FirstOrDefault(), query.GetValueOrDefault("error").FirstOrDefault(), verifier);
    }

    private static (string Url, string State, string Verifier) CreateAuthorizationRequest(
        string scopes, string clientId, string redirectUri = Callback)
    {
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var state = Guid.NewGuid().ToString("N");
        var parameters = new Dictionary<string, string?>
        {
            ["client_id"] = clientId,
            ["redirect_uri"] = redirectUri,
            ["response_type"] = "code",
            ["scope"] = scopes,
            ["state"] = state,
            ["code_challenge_method"] = "S256",
            ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
        };
        var url = QueryHelpers.AddQueryString("/connect/authorize", parameters);
        return (url, state, verifier);
    }

    private static Task<HttpResponseMessage> RefreshAsync(
        HttpClient api, string token, string clientId = ClientId, string? scope = null)
    {
        var fields = new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = clientId,
            ["refresh_token"] = token
        };
        if (scope is not null)
        {
            fields["scope"] = scope;
        }

        return PostAsync(api, "/connect/token", fields);
    }

    private static async Task AssertInvalidGrantAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(Errors.InvalidGrant, json.GetProperty("error").GetString());
        AssertNoTokens(json);
    }

    private static Task<HttpResponseMessage> RevokeAsync(HttpClient api, string token, string clientId = ClientId) =>
        PostAsync(api, "/connect/revoke", new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["token"] = token
        });

    private static async Task<HttpStatusCode> GetProfileStatusAsync(HttpClient api, JsonElement tokens)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.GetProperty("access_token").GetString());
        using var response = await api.SendAsync(request);
        return response.StatusCode;
    }

    private static void AssertNoTokens(JsonElement response)
    {
        Assert.False(response.TryGetProperty("access_token", out _));
        Assert.False(response.TryGetProperty("refresh_token", out _));
        Assert.False(response.TryGetProperty("id_token", out _));
    }

    private static async Task<RefreshState> ReadRefreshStateAsync(IServiceProvider services, bool onlyActive = false,
        string? excludedAuthorizationId = null)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Set<OpenIddictEntityFrameworkCoreToken>().AsNoTracking()
            .Where(token => token.Type == TokenTypeIdentifiers.RefreshToken && token.Authorization != null)
            .Where(token => !onlyActive ||
                (token.Status == Statuses.Valid && token.Authorization!.Status == Statuses.Valid))
            .Where(token => token.Authorization!.Id != excludedAuthorizationId)
            .Select(token => new RefreshState(token.Status, token.RedemptionDate,
                token.Authorization!.Id!, token.Authorization.Status))
            .SingleAsync();
    }

    private static async Task AssertGrantStatusAsync(IServiceProvider services, string authorizationId, string expectedStatus)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var actualStatus = await db.Set<OpenIddictEntityFrameworkCoreAuthorization>().AsNoTracking()
            .Where(grant => grant.Id == authorizationId)
            .Select(grant => grant.Status)
            .SingleAsync();
        Assert.Equal(expectedStatus, actualStatus);
    }

    private static async Task<int> CountRefreshDeadlinesAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Set<OpenIddictEntityFrameworkCoreToken>()
            .Where(token => token.Type == TokenTypeIdentifiers.RefreshToken)
            .Select(token => token.ExpirationDate)
            .Distinct()
            .CountAsync();
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, Dictionary<string, string> fields)
    {
        using var content = new FormUrlEncodedContent(fields);
        return await client.PostAsync(path, content);
    }

    private static string CreatePassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) + "a!";

    private sealed class TestClock : TimeProvider
    {
        public TimeSpan Offset { get; set; }

        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + Offset;
    }

    private sealed record RefreshState(string? TokenStatus, DateTime? RedemptionDate, string AuthorizationId,
        string? AuthorizationStatus);

    private static bool IsRefreshRedemption(DbContext? context) => context?.ChangeTracker
        .Entries<OpenIddictEntityFrameworkCoreToken>()
        .Any(entry => entry.State == EntityState.Modified && entry.Entity.Type == TokenTypeIdentifiers.RefreshToken &&
            entry.Entity.Status == Statuses.Redeemed && entry.OriginalValues.GetValue<string>(nameof(entry.Entity.Status)) == Statuses.Valid)
        == true;

    private static bool IsGrantRevocation(DbContext? context) => context?.ChangeTracker
        .Entries<OpenIddictEntityFrameworkCoreAuthorization>()
        .Any(entry => entry.State == EntityState.Modified && entry.Entity.Status == Statuses.Revoked) == true;

    private sealed class RedemptionWriteFault(bool failAfterWrite) : SaveChangesInterceptor
    {
        private int armed = 1;
        private DbContext? pendingWrite;

        public bool Triggered { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (IsRefreshRedemption(eventData.Context) && Interlocked.Exchange(ref armed, 0) != 0)
            {
                if (!failAfterWrite)
                {
                    Triggered = true;
                    throw new InvalidOperationException("Test fault before the redemption write.");
                }

                pendingWrite = eventData.Context;
            }

            return ValueTask.FromResult(result);
        }

        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData,
            int result, CancellationToken cancellationToken = default)
        {
            if (pendingWrite is not null && ReferenceEquals(eventData.Context, pendingWrite))
            {
                pendingWrite = null;
                Triggered = true;
                throw new InvalidOperationException("Test fault after the redemption write.");
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class DatabaseWriteRace(Func<DbContext?, bool> matchesWrite) : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource bothWritesArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int writes;
        private int conflicts;
        private bool armed;

        public int Conflicts => conflicts;

        public void Arm() => armed = true;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (armed && matchesWrite(eventData.Context))
            {
                if (Interlocked.Increment(ref writes) == 2)
                {
                    bothWritesArrived.TrySetResult();
                }

                await bothWritesArrived.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }

            return result;
        }

        public override ValueTask<InterceptionResult> ThrowingConcurrencyExceptionAsync(ConcurrencyExceptionEventData eventData,
            InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (armed && matchesWrite(eventData.Context))
            {
                Interlocked.Increment(ref conflicts);
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class RevocationWriteFault : SaveChangesInterceptor
    {
        public bool Triggered { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (IsGrantRevocation(eventData.Context))
            {
                Triggered = true;
                throw new InvalidOperationException("Test fault before authorization revocation.");
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class PausedRedemption : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource resume = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task WaitForRedemptionAsync() => reached.Task.WaitAsync(TimeSpan.FromSeconds(10));

        public void Resume() => resume.TrySetResult();

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (IsRefreshRedemption(eventData.Context))
            {
                reached.TrySetResult();
                await resume.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }

            return result;
        }
    }

    private sealed class GrantQueryProbe : DbCommandInterceptor
    {
        public int Reads { get; private set; }
        public bool FailReads { get; set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("\"OpenIddictAuthorizations\"", StringComparison.Ordinal))
            {
                Reads++;
                if (FailReads)
                {
                    throw new InvalidOperationException("Test fault while reading the authorization state.");
                }
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class AuthenticationLogCapture : ILoggerProvider
    {
        public ConcurrentQueue<(LogLevel Level, string Message)> Events { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CaptureLogger(categoryName, Events);

        public void Dispose()
        {
        }

        private sealed class CaptureLogger(string category, ConcurrentQueue<(LogLevel, string)> events) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => category.StartsWith("OpenIddict", StringComparison.Ordinal) ||
                category.StartsWith("FanVerse.Api.Features.Authentication.", StringComparison.Ordinal);

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (IsEnabled(logLevel))
                {
                    events.Enqueue((logLevel, formatter(state, exception) + exception?.Message));
                }
            }
        }
    }

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TestConnectionVariable)))
            {
                Skip = $"Set {TestConnectionVariable} to an isolated PostgreSQL test server.";
            }
        }
    }

    private sealed class PostgresTheoryAttribute : TheoryAttribute
    {
        public PostgresTheoryAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TestConnectionVariable)))
            {
                Skip = $"Set {TestConnectionVariable} to an isolated PostgreSQL test server.";
            }
        }
    }
}
