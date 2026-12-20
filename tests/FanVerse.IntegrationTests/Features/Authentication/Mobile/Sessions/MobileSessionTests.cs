using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mime;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using FanVerse.Application.Features.Authentication.Mobile.Sessions;
using FanVerse.Application.Features.Authorization;
using FanVerse.Infrastructure.Features.Authentication.AccountSessions;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Features.Authentication.Mobile.Sessions;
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

namespace FanVerse.IntegrationTests.Features.Authentication.Mobile.Sessions;

public sealed class MobileSessionTests
{
    private const string Email = "mobile-fan@example.test";
    private const string SecondEmail = "second-fan@example.test";
    private const string Password = "Fixture!Passphrase88";
    private const string SessionPath = "/v1/auth/sessions";
    private const string Callback = "http://127.0.0.1:7777/callback";

    [PostgresFact]
    public async Task SignIn_UsesTheSameAccountAsTheBrowserAndStoresOnlyDigests()
    {
        await using var host = await StartAsync();
        var credentials = await SignInAsync(host.Client, Email);
        var webTokens = await IssueWebTokensAsync(host);
        using var nativeProfile = await ProfileAsync(host.Client, credentials.AccessToken);
        using var webProfile = await ProfileAsync(host.Client, webTokens.Access);
        Assert.Equal(HttpStatusCode.OK, nativeProfile.StatusCode);
        Assert.Equal(HttpStatusCode.OK, webProfile.StatusCode);
        Assert.Equal(await webProfile.Content.ReadAsStringAsync(), await nativeProfile.Content.ReadAsStringAsync());
        var profile = await nativeProfile.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(host.UserId, profile.GetProperty("userId").GetGuid());

        using var patch = new HttpRequestMessage(HttpMethod.Patch, "/v1/me")
        {
            Content = JsonContent.Create(new { userId = host.SecondUserId, displayName = "Unauthorized change" })
        };
        patch.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credentials.AccessToken);
        using var denied = await host.Client.SendAsync(patch);
        Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);

        await using var scope = host.App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(6, await db.Users.CountAsync());
        var digests = await db.Database.SqlQuery<byte[]>($"""SELECT "Digest" AS "Value" FROM "MobileSessionTokens" """).ToArrayAsync();
        Assert.Equal(2, digests.Length);
        Assert.Contains(digests, digest => digest.SequenceEqual(MobileCredential.Digest(credentials.AccessToken, MobileCredentialKind.Access)!));
        Assert.Contains(digests, digest => digest.SequenceEqual(MobileCredential.Digest(credentials.RefreshToken, MobileCredentialKind.Refresh)!));
    }

    [PostgresFact]
    public async Task SignIn_RejectsIneligibleAccountsWithoutExposingTheReason()
    {
        await using var host = await StartAsync();
        await using var scope = host.App.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        const string noPasswordEmail = "no-password@example.test";
        Assert.True((await users.CreateAsync(new ApplicationUser
        {
            UserName = "passwordless-fixture",
            Email = noPasswordEmail,
            EmailConfirmed = true
        })).Succeeded);

        var failed = new[]
        {
            (Email, "wrong"), ("absent@example.test", Password), ("unconfirmed@example.test", Password),
            ("locked@example.test", Password), ("mfa@example.test", Password), ("admin@example.test", Password),
            (noPasswordEmail, Password)
        };
        foreach (var (email, password) in failed)
        {
            using var response = await host.Client.PostAsJsonAsync(SessionPath, new { email, password });
            await AssertRejectedSignInAsync(response);
        }

        var admin = await users.FindByEmailAsync("admin@example.test");
        Assert.NotNull(admin);
        Assert.True((await users.AddToRoleAsync(admin, FanVerseRoles.Fan)).Succeeded);
        using var mixedRole = await host.Client.PostAsJsonAsync(SessionPath, new { email = admin.Email, password = Password });
        await AssertRejectedSignInAsync(mixedRole);
        Assert.Equal(0L, await CountSessionsAsync(host.App));
    }

    [PostgresFact]
    public async Task SignIn_NormalizesEmailAndIssuesIndependentSessions()
    {
        await using var host = await StartAsync();
        var first = await SignInAsync(host.Client, $"  {SecondEmail.ToUpperInvariant()}  ");
        var second = await SignInAsync(host.Client, SecondEmail);
        Assert.NotEqual(first.AccessToken, second.AccessToken);
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        foreach (var credentials in new[] { first, second })
        {
            using var profile = await ProfileAsync(host.Client, credentials.AccessToken);
            Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
            var body = await profile.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(host.SecondUserId, body.GetProperty("userId").GetGuid());
        }
        Assert.Equal(2L, await CountSessionsAsync(host.App));
    }

    [PostgresFact]
    public async Task SignIn_WhenPasswordIsAtTheLengthLimit_ValidatesCredentials()
    {
        await using var host = await StartAsync();
        var password = Password.PadRight(1024, 'x');
        await using var scope = host.App.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(host.UserId.ToString());
        Assert.NotNull(user);
        Assert.True((await users.ChangePasswordAsync(user, Password, password)).Succeeded);

        await SignInAsync(host.Client, Email, password);
    }

    [PostgresFact]
    public async Task SignIn_WhenRequestIsInvalid_RejectsWithoutUsingTheAccountBudget()
    {
        await using var host = await StartAsync(attemptsPerAccount: 1);
        var invalidRequests = new (string Name, HttpContent Content, HttpStatusCode Status)[]
        {
            ("missing body", new StringContent("", Encoding.UTF8, MediaTypeNames.Application.Json), HttpStatusCode.BadRequest),
            ("malformed JSON", new StringContent("{", Encoding.UTF8, MediaTypeNames.Application.Json), HttpStatusCode.BadRequest),
            ("missing email", JsonContent.Create(new { password = Password }), HttpStatusCode.BadRequest),
            ("blank email", JsonContent.Create(new { email = " ", password = Password }), HttpStatusCode.BadRequest),
            ("invalid email", JsonContent.Create(new { email = "not-an-email", password = Password }), HttpStatusCode.BadRequest),
            ("email with display name", JsonContent.Create(new { email = $"Fan <{Email}>", password = Password }), HttpStatusCode.BadRequest),
            ("overlong email", JsonContent.Create(new { email = new string('a', 257) + "@example.test", password = Password }), HttpStatusCode.BadRequest),
            ("missing password", JsonContent.Create(new { email = Email }), HttpStatusCode.BadRequest),
            ("empty password", JsonContent.Create(new { email = Email, password = "" }), HttpStatusCode.BadRequest),
            ("overlong password", JsonContent.Create(new { email = Email, password = new string('a', 1025) }), HttpStatusCode.BadRequest),
            ("unsupported media type", new FormUrlEncodedContent(new Dictionary<string, string> { ["email"] = Email }), HttpStatusCode.UnsupportedMediaType)
        };
        foreach (var (name, content, status) in invalidRequests)
        {
            using (content)
            using (var response = await host.Client.PostAsync(SessionPath, content))
            {
                Assert.True(response.StatusCode == status, $"{name}: expected {status}, received {response.StatusCode}.");
                await AssertNoSignInCredentialsAsync(response);
            }
        }

        Assert.Equal(0L, await CountSessionsAsync(host.App));
        await SignInAsync(host.Client, Email);
    }

    [PostgresFact]
    public async Task SignIn_WhenBodyExceedsLimit_Returns413()
    {
        await using var host = await StartAsync();
        using var response = await host.Client.PostAsJsonAsync(SessionPath, new
        {
            email = Email,
            password = Password,
            padding = new string('a', 8192)
        });
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        await AssertNoSignInCredentialsAsync(response);
        Assert.Equal(0L, await CountSessionsAsync(host.App));
    }

    [PostgresFact]
    public async Task SignIn_WhenFailuresTriggerLockout_RequiresLockoutExpiry()
    {
        await using var host = await StartAsync();
        var maxAttempts = host.App.Services.GetRequiredService<IOptions<IdentityOptions>>().Value.Lockout.MaxFailedAccessAttempts;
        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            using var response = await host.Client.PostAsJsonAsync(SessionPath, new { email = Email, password = "wrong" });
            await AssertRejectedSignInAsync(response);
        }

        await using var scope = host.App.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(host.UserId.ToString());
        Assert.NotNull(user);
        Assert.True(await users.IsLockedOutAsync(user));
        using var locked = await host.Client.PostAsJsonAsync(SessionPath, new { email = Email, password = Password });
        await AssertRejectedSignInAsync(locked);
        Assert.Equal(0L, await CountSessionsAsync(host.App));

        Assert.True((await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(-1))).Succeeded);
        await SignInAsync(host.Client, Email);
    }

    [PostgresFact]
    public async Task SignIn_WhenPasswordIsCorrect_ResetsTheFailureCounter()
    {
        await using var host = await StartAsync();
        using var wrong = await host.Client.PostAsJsonAsync(SessionPath, new { email = Email, password = "wrong" });
        await AssertRejectedSignInAsync(wrong);

        await using (var scope = host.App.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Equal(1, await db.Users.Where(user => user.Id == host.UserId).Select(user => user.AccessFailedCount).SingleAsync());
        }
        await SignInAsync(host.Client, Email);
        await using var verification = host.App.Services.CreateAsyncScope();
        var verifiedDb = verification.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0, await verifiedDb.Users.Where(user => user.Id == host.UserId).Select(user => user.AccessFailedCount).SingleAsync());
    }

    [PostgresTheory]
    [InlineData(1, 600, false)]
    [InlineData(120, 1, true)]
    public async Task SignIn_WhenSharedBudgetIsExhausted_RejectsAnotherAccount(int attemptsPerIp, int attemptsTotal,
        bool providesRetryAfter)
    {
        await using var host = await StartAsync(attemptsPerIp: attemptsPerIp, attemptsTotal: attemptsTotal);
        await SignInAsync(host.Client, Email);
        using var response = await host.Client.PostAsJsonAsync(SessionPath, new { email = SecondEmail, password = Password });
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        if (providesRetryAfter)
        {
            Assert.InRange(response.Headers.RetryAfter?.Delta?.TotalSeconds ?? 0, 1, 60);
        }
        await AssertNoSignInCredentialsAsync(response);
        Assert.Equal(1L, await CountSessionsAsync(host.App));
    }

    [PostgresFact]
    public async Task SignIn_WhenCredentialWriteFails_RollsBackAndAllowsRetry()
    {
        var failure = new MobileCredentialWriteFailure();
        await using var host = await StartAsync(interceptor: failure);
        failure.Arm();
        using var response = await host.Client.PostAsJsonAsync(SessionPath, new { email = Email, password = Password });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        await AssertNoSignInCredentialsAsync(response, "Sign-in is temporarily unavailable.");
        Assert.Equal(0L, await CountSessionsAsync(host.App));
        await using var scope = host.App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0L, await db.Database.SqlQuery<long>($"""SELECT count(*) AS "Value" FROM "MobileSessionTokens" """).SingleAsync());
        await SignInAsync(host.Client, Email);
    }

    [PostgresFact]
    public async Task SignIn_UsesIndependentRateBudgetsForUsersBehindOneIp()
    {
        await using var host = await StartAsync(attemptsPerAccount: 1);
        using var first = await host.Client.PostAsJsonAsync(SessionPath, new { email = Email, password = "wrong" });
        Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
        using var blocked = await host.Client.PostAsJsonAsync(SessionPath, new { email = Email.ToUpperInvariant(), password = Password });
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.NotNull(blocked.Headers.RetryAfter);
        await SignInAsync(host.Client, SecondEmail);
    }

    [PostgresFact]
    public async Task Profile_RejectsWrongPurposeAndExpiredCredentials()
    {
        await using var host = await StartAsync();
        var credentials = await SignInAsync(host.Client, Email);
        var webTokens = await IssueWebTokensAsync(host);
        foreach (var token in new[] { credentials.RefreshToken, webTokens.Identity, webTokens.Refresh,
                     MobileCredential.Generate(MobileCredentialKind.Access) })
        {
            using var denied = await ProfileAsync(host.Client, token);
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        }

        using var duplicate = new HttpRequestMessage(HttpMethod.Get, "/v1/me");
        Assert.True(duplicate.Headers.TryAddWithoutValidation("Authorization",
            new[] { $"Bearer {webTokens.Access}", $"Bearer {credentials.AccessToken}" }));
        using var duplicateResponse = await host.Client.SendAsync(duplicate);
        Assert.Equal(HttpStatusCode.Unauthorized, duplicateResponse.StatusCode);

        host.Clock.Advance(MobileCredential.AccessLifetime);
        using var expired = await ProfileAsync(host.Client, credentials.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }

    [PostgresFact]
    public async Task SignIn_WhenMobileIsDisabled_DoesNotIssueCredentials()
    {
        await using var host = await StartAsync(enabled: false);
        using var response = await host.Client.PostAsJsonAsync(SessionPath, new { email = Email, password = Password });
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0L, await CountSessionsAsync(host.App));
        var web = await IssueWebTokensAsync(host);
        using var profile = await ProfileAsync(host.Client, web.Access);
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
    }

    [PostgresFact]
    public async Task Refresh_ReplayRevokesOnlyItsFamilyAndUsesTheOriginalDeadline()
    {
        await using var host = await StartAsync();
        var original = await SignInAsync(host.Client, Email);
        var otherDevice = await SignInAsync(host.Client, Email);
        var web = await IssueWebTokensAsync(host);
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        using var rotated = await RefreshAsync(host.Client, original.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var successor = (await rotated.Content.ReadFromJsonAsync<MobileSessionCredentials>())!;
        Assert.NotEqual(original.RefreshToken, successor.RefreshToken);
        Assert.Equal(original.RefreshExpiresAt, successor.RefreshExpiresAt);
        using var otherRenewed = await RefreshAsync(host.Client, otherDevice.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, otherRenewed.StatusCode);
        var currentOther = (await otherRenewed.Content.ReadFromJsonAsync<MobileSessionCredentials>())!;

        using var replayed = await RefreshAsync(host.Client, original.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, replayed.StatusCode);
        using var invalidSuccessor = await ProfileAsync(host.Client, successor.AccessToken);
        using var otherProfile = await ProfileAsync(host.Client, currentOther.AccessToken);
        using var webProfile = await ProfileAsync(host.Client, web.Access);
        Assert.Equal(HttpStatusCode.Unauthorized, invalidSuccessor.StatusCode);
        Assert.Equal(HttpStatusCode.OK, otherProfile.StatusCode);
        Assert.Equal(HttpStatusCode.OK, webProfile.StatusCode);
    }

    [PostgresFact]
    public async Task Refresh_ConcurrentSpendIssuesOnePairAndReplayClosesTheFamily()
    {
        var barrier = new ConcurrentRefreshBarrier();
        await using var host = await StartAsync(interceptor: barrier);
        var original = await SignInAsync(host.Client, Email);
        barrier.Arm();
        var first = RefreshAsync(host.Client, original.RefreshToken);
        await barrier.WaitForWriteAsync();
        var second = RefreshAsync(host.Client, original.RefreshToken);
        try
        {
            await barrier.WaitForConcurrentLockAsync();
        }
        finally
        {
            barrier.Resume();
        }
        var result = await Task.WhenAll(first, second);
        using var rejected = result.Single(response => response.StatusCode == HttpStatusCode.Unauthorized);
        using var rotated = result.Single(response => response.StatusCode == HttpStatusCode.OK);
        var successor = (await rotated.Content.ReadFromJsonAsync<MobileSessionCredentials>())!;
        using var profile = await ProfileAsync(host.Client, successor.AccessToken);
        using var refresh = await RefreshAsync(host.Client, successor.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, profile.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);

    }

    [PostgresFact]
    public async Task Revoke_AcceptsTheRotatedPredecessorAndIsIdempotent()
    {
        await using var host = await StartAsync();
        var original = await SignInAsync(host.Client, Email);
        var other = await SignInAsync(host.Client, Email);
        using var rotated = await RefreshAsync(host.Client, original.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var successor = (await rotated.Content.ReadFromJsonAsync<MobileSessionCredentials>())!;

        foreach (var token in new[] { original.RefreshToken, successor.RefreshToken, MobileCredential.Generate(MobileCredentialKind.Refresh) })
        {
            using var response = await RevokeAsync(host.Client, token);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        using var closed = await ProfileAsync(host.Client, successor.AccessToken);
        using var unchanged = await ProfileAsync(host.Client, other.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, closed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, unchanged.StatusCode);
    }

    [PostgresFact]
    public async Task Revoke_ConcurrentRefreshCannotLeaveAUsableSuccessor()
    {
        await using var host = await StartAsync();
        var original = await SignInAsync(host.Client, Email);
        var refreshTask = RefreshAsync(host.Client, original.RefreshToken);
        var revokeTask = RevokeAsync(host.Client, original.RefreshToken);
        await Task.WhenAll(refreshTask, revokeTask);
        using var refresh = await refreshTask;
        using var revoked = await revokeTask;
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        if (refresh.StatusCode == HttpStatusCode.OK)
        {
            var successor = (await refresh.Content.ReadFromJsonAsync<MobileSessionCredentials>())!;
            using var invalid = await ProfileAsync(host.Client, successor.AccessToken);
            Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        }
        else
        {
            Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        }

        using var current = await ProfileAsync(host.Client, original.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, current.StatusCode);
    }

    [PostgresFact]
    public async Task Refresh_WhenSuccessorWriteFails_PreservesThePredecessorAndEnforcesAbsoluteExpiry()
    {
        var fault = new MobileCredentialWriteFailure();
        await using var host = await StartAsync(interceptor: fault);
        var original = await SignInAsync(host.Client, Email);
        fault.Arm();
        using var failed = await RefreshAsync(host.Client, original.RefreshToken);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        using var active = await ProfileAsync(host.Client, original.AccessToken);
        Assert.Equal(HttpStatusCode.OK, active.StatusCode);

        host.Clock.Advance(MobileCredential.SessionLifetime - TimeSpan.FromMinutes(5));
        await using (var scope = host.App.Services.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<MobileSessionStore>();
            await store.PruneExpiredAsync(CancellationToken.None);
        }

        using var rotated = await RefreshAsync(host.Client, original.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var successor = (await rotated.Content.ReadFromJsonAsync<MobileSessionCredentials>())!;
        Assert.Equal(300, successor.AccessExpiresIn);
        Assert.Equal(original.RefreshExpiresAt, successor.RefreshExpiresAt);
        host.Clock.Advance(TimeSpan.FromMinutes(5));
        using var expired = await RefreshAsync(host.Client, successor.RefreshToken);
        using var expiredAccess = await ProfileAsync(host.Client, successor.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, expiredAccess.StatusCode);
    }

    [PostgresFact]
    public async Task Reset_RevokesBothChannelsAtomicallyAndLeavesAnotherAccountActive()
    {
        var fault = new MobileRevocationWriteFailure();
        await using var host = await StartAsync(interceptor: fault);
        var mobile = await SignInAsync(host.Client, Email);
        var other = await SignInAsync(host.Client, SecondEmail);
        var web = await IssueWebTokensAsync(host);
        var proof = await CreateResetProofAsync(host);
        const string newPassword = "Another!Fixture91";

        fault.Arm();
        var failure = await Record.ExceptionAsync(() => ResetAsync(host, proof, newPassword));
        Assert.NotNull(failure);
        Assert.Contains("Injected mobile revocation write failure.", failure.ToString());
        using var beforeMobile = await ProfileAsync(host.Client, mobile.AccessToken);
        using var beforeWeb = await ProfileAsync(host.Client, web.Access);
        Assert.Equal(HttpStatusCode.OK, beforeMobile.StatusCode);
        Assert.Equal(HttpStatusCode.OK, beforeWeb.StatusCode);

        Assert.True((await ResetAsync(host, proof, newPassword)).Succeeded);
        using var afterMobile = await ProfileAsync(host.Client, mobile.AccessToken);
        using var oldRefresh = await RefreshAsync(host.Client, mobile.RefreshToken);
        using var afterWeb = await ProfileAsync(host.Client, web.Access);
        using var unaffected = await ProfileAsync(host.Client, other.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, afterMobile.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, oldRefresh.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, afterWeb.StatusCode);
        Assert.Equal(HttpStatusCode.OK, unaffected.StatusCode);
        Assert.False((await ResetAsync(host, proof, "Unused!Fixture55")).Succeeded);
        await SignInAsync(host.Client, Email, newPassword);
    }

    [PostgresFact]
    public async Task Reset_WhenRefreshIsInFlight_InvalidatesTheSuccessor()
    {
        var barrier = new ConcurrentRefreshBarrier();
        await using var host = await StartAsync(interceptor: barrier);
        var original = await SignInAsync(host.Client, Email);
        var proof = await CreateResetProofAsync(host);
        barrier.Arm();
        var rotating = RefreshAsync(host.Client, original.RefreshToken);
        await barrier.WaitForWriteAsync();
        var reset = ResetAsync(host, proof, "Updated!Fixture92");
        try
        {
            await barrier.WaitForConcurrentLockAsync();
        }
        finally
        {
            barrier.Resume();
        }

        Assert.True((await reset).Succeeded);
        using var refreshed = await rotating;
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var successor = (await refreshed.Content.ReadFromJsonAsync<MobileSessionCredentials>())!;
        using var after = await ProfileAsync(host.Client, successor.AccessToken);
        using var refresh = await RefreshAsync(host.Client, successor.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [PostgresFact]
    public async Task RevokeAll_RequiresMobileAccessAndCurrentPasswordThenRevokesBothChannels()
    {
        await using var host = await StartAsync();
        var first = await SignInAsync(host.Client, Email);
        var second = await SignInAsync(host.Client, Email);
        var other = await SignInAsync(host.Client, SecondEmail);
        var web = await IssueWebTokensAsync(host);

        using var webAttempt = await RevokeAllAsync(web.Access, Password);
        using var wrongPassword = await RevokeAllAsync(first.AccessToken, "wrong");
        using var before = await ProfileAsync(host.Client, second.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, webAttempt.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        using var signedOut = await RevokeAllAsync(first.AccessToken, Password);
        Assert.Equal(HttpStatusCode.NoContent, signedOut.StatusCode);
        foreach (var token in new[] { first.AccessToken, second.AccessToken, web.Access })
        {
            using var closed = await ProfileAsync(host.Client, token);
            Assert.Equal(HttpStatusCode.Unauthorized, closed.StatusCode);
        }

        using var stillActive = await ProfileAsync(host.Client, other.AccessToken);
        Assert.Equal(HttpStatusCode.OK, stillActive.StatusCode);
        await SignInAsync(host.Client, Email);

        async Task<HttpResponseMessage> RevokeAllAsync(string accessToken, string password)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, SessionPath + "/revoke-all")
            {
                Content = JsonContent.Create(new { password })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            return await host.Client.SendAsync(request);
        }
    }

    private static async Task<string> CreateResetProofAsync(TestHost host)
    {
        await using var scope = host.App.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(host.UserId.ToString());
        return await users.GeneratePasswordResetTokenAsync(user!);
    }

    private static async Task<IdentityResult> ResetAsync(TestHost host, string proof, string password)
    {
        await using var scope = host.App.Services.CreateAsyncScope();
        var recovery = scope.ServiceProvider.GetRequiredService<AccountSessionStore>();
        var result = await recovery.ResetPasswordAsync(host.UserId, proof, password, CancellationToken.None);
        return result.Result;
    }

    private static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string refreshToken) =>
        client.PostAsJsonAsync(SessionPath + "/refresh", new { refreshToken });

    private static Task<HttpResponseMessage> RevokeAsync(HttpClient client, string refreshToken) =>
        client.PostAsJsonAsync(SessionPath + "/revoke", new { refreshToken });

    private static async Task AssertRejectedSignInAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await AssertNoSignInCredentialsAsync(response, "Invalid email or password.");
    }

    private static async Task AssertNoSignInCredentialsAsync(HttpResponseMessage response, string? expectedTitle = null)
    {
        Assert.False(response.Headers.Contains("Set-Cookie"));
        if (response.Content.Headers.ContentType is null)
        {
            Assert.Null(expectedTitle);
            Assert.Empty(await response.Content.ReadAsStringAsync());
            return;
        }

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(problem.TryGetProperty("accessToken", out _));
        Assert.False(problem.TryGetProperty("refreshToken", out _));
        if (expectedTitle is not null)
        {
            Assert.Equal(expectedTitle, problem.GetProperty("title").GetString());
        }
    }

    private static async Task<MobileSessionCredentials> SignInAsync(HttpClient client, string email, string password = Password)
    {
        using var response = await client.PostAsJsonAsync(SessionPath, new { email, password });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.True(response.Headers.CacheControl?.NoStore);
        var credentials = await response.Content.ReadFromJsonAsync<MobileSessionCredentials>();
        Assert.NotNull(credentials);
        Assert.Equal("Bearer", credentials.TokenType);
        Assert.Equal(900, credentials.AccessExpiresIn);
        Assert.NotEqual(credentials.AccessToken, credentials.RefreshToken);
        Assert.StartsWith(MobileCredential.AccessPrefix, credentials.AccessToken);
        Assert.StartsWith(MobileCredential.RefreshPrefix, credentials.RefreshToken);
        return credentials;
    }

    private static async Task<HttpResponseMessage> ProfileAsync(HttpClient client, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    private static async Task<(string Access, string Identity, string Refresh)> IssueWebTokensAsync(TestHost host)
    {
        using var browser = CreateClient(GetAddress(host.App), host.Certificate, useCookies: true);
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var authorize = QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>
        {
            ["client_id"] = "mobile-regression",
            ["redirect_uri"] = Callback,
            ["response_type"] = "code",
            ["scope"] = "openid offline_access",
            ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))),
            ["code_challenge_method"] = "S256"
        });
        using var challenge = await browser.GetAsync(authorize);
        Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
        using var form = await browser.GetAsync(challenge.Headers.Location);
        var fields = await ReadHiddenFieldsAsync(form);
        fields["email"] = Email;
        fields["password"] = Password;
        using var login = await browser.PostAsync("/account/login", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        using var redirect = await browser.GetAsync(login.Headers.Location);
        Assert.Equal(HttpStatusCode.Redirect, redirect.StatusCode);
        var code = QueryHelpers.ParseQuery(redirect.Headers.Location!.Query)["code"].ToString();
        Assert.NotEmpty(code);
        using var exchange = await host.Client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = "mobile-regression",
            ["redirect_uri"] = Callback,
            ["code"] = code,
            ["code_verifier"] = verifier
        }));
        Assert.Equal(HttpStatusCode.OK, exchange.StatusCode);
        var payload = await exchange.Content.ReadFromJsonAsync<JsonElement>();
        return (payload.GetProperty("access_token").GetString()!, payload.GetProperty("id_token").GetString()!,
            payload.GetProperty("refresh_token").GetString()!);
    }

    private static async Task<long> CountSessionsAsync(WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Database.SqlQuery<long>($"""SELECT count(*) AS "Value" FROM "MobileSessions" """).SingleAsync();
    }

    private static async Task<TestHost> StartAsync(bool enabled = true, int attemptsPerAccount = 10,
        IInterceptor? interceptor = null, int attemptsPerIp = 120, int attemptsTotal = 600)
    {
        var certificate = CreateCertificate();
        var builder = CreateBuilder(certificate, "fanverse_mobile_test", interceptor);
        builder.Configuration["Auth:Mobile:IssuanceEnabled"] = enabled.ToString();
        builder.Configuration["Auth:Mobile:ValidationEnabled"] = enabled.ToString();
        builder.Configuration["Auth:Mobile:LoginAttemptsPerAccount"] = attemptsPerAccount.ToString();
        builder.Configuration["Auth:Mobile:LoginAttemptsPerIp"] = attemptsPerIp.ToString();
        builder.Configuration["Auth:Mobile:LoginAttemptsTotal"] = attemptsTotal.ToString();
        var clock = new TestClock();
        builder.Services.AddSingleton<TimeProvider>(clock);
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();
        app.MapControllers();

        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.True(await db.Database.EnsureCreatedAsync());
            var identity = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
            Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(FanVerseRoles.Fan))).Succeeded);
            Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(FanVerseRoles.PlatformAdmin))).Succeeded);
            var user = await CreateAccountAsync(Email);
            Assert.True((await identity.AddToRoleAsync(user, FanVerseRoles.Fan)).Succeeded);
            var second = await CreateAccountAsync(SecondEmail);
            await CreateAccountAsync("unconfirmed@example.test", confirmed: false);
            var locked = await CreateAccountAsync("locked@example.test");
            Assert.True((await identity.SetLockoutEndDateAsync(locked, DateTimeOffset.UtcNow.AddHours(1))).Succeeded);
            await CreateAccountAsync("mfa@example.test", mfa: true);
            var admin = await CreateAccountAsync("admin@example.test");
            Assert.True((await identity.AddToRoleAsync(admin, FanVerseRoles.PlatformAdmin)).Succeeded);

            var applications = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            await applications.CreateAsync(new OpenIddictApplicationDescriptor
            {
                ClientId = "mobile-regression",
                ClientType = ClientTypes.Public,
                ApplicationType = ApplicationTypes.Native,
                ConsentType = ConsentTypes.Implicit,
                RedirectUris = { new Uri(Callback) },
                Permissions =
                {
                    Permissions.Endpoints.Authorization,
                    Permissions.Endpoints.Token,
                    Permissions.GrantTypes.AuthorizationCode,
                    Permissions.GrantTypes.RefreshToken,
                    Permissions.ResponseTypes.Code
                }
            });

            await app.StartAsync();
            return new TestHost(app, certificate, CreateClient(GetAddress(app), certificate, useCookies: false),
                user.Id, second.Id, clock);

            async Task<ApplicationUser> CreateAccountAsync(string email, bool confirmed = true, bool mfa = false)
            {
                var account = new ApplicationUser
                {
                    UserName = Guid.NewGuid().ToString("N"),
                    Email = email,
                    EmailConfirmed = confirmed,
                    TwoFactorEnabled = mfa
                };
                Assert.True((await identity.CreateAsync(account, Password)).Succeeded);
                return account;
            }
        }
        catch
        {
            await app.DisposeAsync();
            certificate.Dispose();
            throw;
        }
    }

    private sealed record TestHost(WebApplication App, X509Certificate2 Certificate, HttpClient Client,
        Guid UserId, Guid SecondUserId, TestClock Clock) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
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

    private sealed class TestClock : TimeProvider
    {
        private long offsetTicks;
        private readonly DateTimeOffset start = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => start.AddTicks(Interlocked.Read(ref offsetTicks));
        public void Advance(TimeSpan duration) => Interlocked.Add(ref offsetTicks, duration.Ticks);
    }

    private sealed class MobileCredentialWriteFailure : DbCommandInterceptor
    {
        private int armed;
        public void Arm() => Interlocked.Exchange(ref armed, 1);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("INSERT INTO \"MobileSessionTokens\"", StringComparison.Ordinal) &&
                Interlocked.Exchange(ref armed, 0) == 1)
            {
                throw new TimeoutException("Injected credential persistence failure.");
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class MobileRevocationWriteFailure : DbCommandInterceptor
    {
        private int armed;
        public void Arm() => Interlocked.Exchange(ref armed, 1);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE \"MobileSessions\"", StringComparison.Ordinal) &&
                Interlocked.Exchange(ref armed, 0) == 1)
            {
                throw new TimeoutException("Injected mobile revocation write failure.");
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class ConcurrentRefreshBarrier : DbCommandInterceptor
    {
        private readonly TaskCompletionSource writing = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource concurrentLock = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int armed;

        public void Arm() => Interlocked.Exchange(ref armed, 1);
        public Task WaitForWriteAsync() => writing.Task.WaitAsync(TimeSpan.FromSeconds(10));
        public Task WaitForConcurrentLockAsync() => concurrentLock.Task.WaitAsync(TimeSpan.FromSeconds(10));
        public void Resume() => resume.TrySetResult();

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE \"MobileSessionTokens\"", StringComparison.Ordinal) &&
                Interlocked.Exchange(ref armed, 0) == 1)
            {
                writing.TrySetResult();
                await resume.Task.WaitAsync(cancellationToken);
            }
            else if (writing.Task.IsCompleted &&
                command.CommandText.Contains("FROM \"AspNetUsers\"", StringComparison.Ordinal) &&
                command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal))
            {
                concurrentLock.TrySetResult();
            }

            return result;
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
}
