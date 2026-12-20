using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using FanVerse.Api.Features.Authentication.AccountEmail;
using FanVerse.Api.Features.Authentication.PasswordRecovery;
using FanVerse.Api.Features.Authentication.Registration;
using FanVerse.Application.Features.Authentication.Mobile.Sessions;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static FanVerse.IntegrationTests.Fixtures.HttpsTestApp;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace FanVerse.IntegrationTests.Features.Authentication.PasswordRecovery;

public sealed class PasswordRecoveryTests
{
    private const string Forgot = "/account/forgot-password";
    private const string Reset = "/account/reset-password";
    private const string Email = "recover@example.test";
    private const string OtherEmail = "other@example.test";
    private const string Unconfirmed = "unconfirmed@example.test";
    private const string ClientId = "recovery-test";
    private const string Callback = "http://127.0.0.1:7777/recovery-callback";
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(15);
    private readonly string oldPassword = NewPassword();
    private readonly string newPassword = NewPassword();

    [PostgresFact]
    public async Task Recovery_ChangesPasswordOnce_AndClosesOnlyThatAccountsSessions()
    {
        var mail = new CapturingMail { PauseFirstMessage = true };
        await using var test = await StartAsync(mail);
        using var browser = test.Browser();
        using var secondBrowser = test.Browser();
        using var other = test.Browser();
        using var api = test.Api();
        await SignInAsync(browser, Email, oldPassword);
        await SignInAsync(secondBrowser, Email, oldPassword);
        await SignInAsync(other, OtherEmail, oldPassword);
        var original = await IssueTokensAsync(browser, api, "openid offline_access");
        var codeOnly = await IssueTokensAsync(secondBrowser, api, Scopes.OpenId);
        var otherTokens = await IssueTokensAsync(other, api, "openid offline_access");
        var outstandingCode = await GetCodeAsync(browser, Scopes.OpenId);
        Assert.Equal(HttpStatusCode.OK, await ReadProfileAsync(api, original));

        using var recoveryBrowser = test.Browser();
        var confirmed = await RequestLinkAsync(recoveryBrowser, Email);
        var mailMessage = await mail.NextAsync();
        Assert.Equal(Email, mailMessage.Address);
        Assert.Equal(confirmed, await RequestLinkAsync(recoveryBrowser, "unknown@example.test"));
        Assert.Equal(confirmed, await RequestLinkAsync(recoveryBrowser, Unconfirmed));
        mail.Resume();

        var link = ExtractLink(mailMessage);
        using var scanner = test.Api();
        using var scanned = await scanner.GetAsync(link.PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, scanned.StatusCode);
        Assert.True(scanned.Headers.CacheControl?.NoStore);
        Assert.Equal("no-referrer", scanned.Headers.GetValues("Referrer-Policy").Single());
        using var firstPage = await recoveryBrowser.GetAsync(link.PathAndQuery);
        using var otherRecoveryBrowser = test.Browser();
        using var secondPage = await otherRecoveryBrowser.GetAsync(link.PathAndQuery);
        var firstFields = await ReadHiddenFieldsAsync(firstPage);
        var secondFields = await ReadHiddenFieldsAsync(secondPage);
        SetPassword(firstFields, newPassword);
        SetPassword(secondFields, newPassword);

        var missingAntiforgery = new Dictionary<string, string>(firstFields);
        missingAntiforgery.Remove("__RequestVerificationToken");
        using var rejected = await PostAsync(recoveryBrowser, Reset, missingAntiforgery);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);

        var wrongAccount = QueryHelpers.AddQueryString(Reset, new Dictionary<string, string?>
        {
            ["userId"] = test.OtherUserId.ToString(),
            ["proof"] = firstFields["Proof"]
        });
        using var foreign = await recoveryBrowser.GetAsync(wrongAccount);
        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);

        await using (var scope = test.App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountRegistration>().SendVerificationAsync(Email, CancellationToken.None);
        }

        var registrationMessage = await mail.NextAsync();
        var registrationLink = new Uri(Assert.Single(registrationMessage.Text.Split('\n'),
            line => line.StartsWith("https://", StringComparison.Ordinal)));
        var registrationProof = QueryHelpers.ParseQuery(registrationLink.Query)["proof"].ToString();
        using var crossPurpose = await PostAsync(recoveryBrowser, Reset, new(firstFields) { ["Proof"] = registrationProof });
        Assert.Equal(HttpStatusCode.BadRequest, crossPurpose.StatusCode);
        var malformed = new Dictionary<string, string>(firstFields) { ["Proof"] = "!" };
        using var altered = await PostAsync(recoveryBrowser, Reset, malformed);
        Assert.Equal(HttpStatusCode.BadRequest, altered.StatusCode);
        var weakPassword = new Dictionary<string, string>(firstFields) { ["Password"] = "x", ["ConfirmPassword"] = "x" };
        using var weak = await PostAsync(recoveryBrowser, Reset, weakPassword);
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await ReadProfileAsync(api, original));

        var results = await Task.WhenAll(PostAsync(recoveryBrowser, Reset, firstFields),
            PostAsync(otherRecoveryBrowser, Reset, secondFields));
        using var success = Assert.Single(results, result => result.StatusCode == HttpStatusCode.Redirect);
        using var conflict = Assert.Single(results, result => result.StatusCode == HttpStatusCode.BadRequest);
        Assert.Equal(Reset + "/completed", success.Headers.Location?.OriginalString);
        var notification = await mail.NextAsync();
        Assert.Equal(Email, notification.Address);
        Assert.Contains("password changed", notification.Subject);
        Assert.DoesNotContain("https://", notification.Text);

        using var usedLink = await recoveryBrowser.GetAsync(link.PathAndQuery);
        Assert.Equal(HttpStatusCode.BadRequest, usedLink.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await ReadProfileAsync(api, original));
        Assert.Equal(HttpStatusCode.Unauthorized, await ReadProfileAsync(api, codeOnly));
        using var refresh = await RefreshAsync(api, original);
        await AssertInvalidGrantAsync(refresh);
        using var exchange = await ExchangeAsync(api, outstandingCode);
        await AssertInvalidGrantAsync(exchange);
        using var stale = await browser.GetAsync(AuthorizationRequest(Scopes.OpenId).Path);
        Assert.Equal(HttpStatusCode.Redirect, stale.StatusCode);
        Assert.Equal("/account/login", stale.Headers.Location!.AbsolutePath, ignoreCase: true);
        Assert.Equal(HttpStatusCode.OK, await ReadProfileAsync(api, otherTokens));
        using var otherRefresh = await RefreshAsync(api, otherTokens);
        Assert.Equal(HttpStatusCode.OK, otherRefresh.StatusCode);

        using var fresh = test.Browser();
        await SignInAsync(fresh, Email, oldPassword, HttpStatusCode.BadRequest);
        await SignInAsync(fresh, Email, newPassword);
        Assert.Equal(HttpStatusCode.OK, await ReadProfileAsync(api, await IssueTokensAsync(fresh, api, Scopes.OpenId)));
    }

    [PostgresFact]
    public async Task Recovery_WhenRevocationWriteFails_RollsBackPasswordAndCanRetry()
    {
        var fault = new RevocationFault();
        var mail = new CapturingMail();
        await using var test = await StartAsync(mail, fault);
        using var browser = test.Browser();
        using var api = test.Api();
        await SignInAsync(browser, Email, oldPassword);
        var session = await IssueTokensAsync(browser, api, Scopes.OpenId);
        await RequestLinkAsync(browser, Email);
        var link = ExtractLink(await mail.NextAsync());
        using var page = await browser.GetAsync(link.PathAndQuery);
        var form = await ReadHiddenFieldsAsync(page);
        SetPassword(form, newPassword);
        fault.Arm();

        using var failed = await PostAsync(browser, Reset, form);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await ReadProfileAsync(api, session));
        using var verify = test.Browser();
        await SignInAsync(verify, Email, oldPassword);

        using var retried = await PostAsync(browser, Reset, form);
        Assert.Equal(HttpStatusCode.Redirect, retried.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await ReadProfileAsync(api, session));
        Assert.Contains("password changed", (await mail.NextAsync()).Subject);
    }

    [PostgresFact]
    public async Task Recovery_RejectsAnExpiredResetLink()
    {
        var mail = new CapturingMail();
        await using var test = await StartAsync(mail, tokenLifetime: TimeSpan.FromSeconds(-1));
        using var browser = test.Browser();
        await RequestLinkAsync(browser, Email);
        var link = ExtractLink(await mail.NextAsync());
        using var expired = await browser.GetAsync(link.PathAndQuery);
        Assert.Equal(HttpStatusCode.BadRequest, expired.StatusCode);
        await SignInAsync(browser, Email, oldPassword);
    }

    [PostgresFact]
    public async Task Recovery_WhenEmailDeliveryFails_AllowsRetryAndLimitsFurtherRequests()
    {
        var mail = new CapturingMail { FailFirstMessage = true };
        await using var test = await StartAsync(mail, requestsPerIp: 5);
        using var browser = test.Browser();

        var confirmation = await RequestLinkAsync(browser, Email);
        Assert.Equal(Email, (await mail.NextAsync()).Address);
        Assert.Equal(confirmation, await RequestLinkAsync(browser, Email.ToUpperInvariant()));
        var retry = ExtractLink(await mail.NextAsync());
        Assert.Equal(confirmation, await RequestLinkAsync(browser, Email));
        Assert.Equal(Email, (await mail.NextAsync()).Address);

        Assert.Equal(confirmation, await RequestLinkAsync(browser, Email));
        Assert.Equal(confirmation, await RequestLinkAsync(browser, OtherEmail));
        Assert.Equal(OtherEmail, (await mail.NextAsync()).Address);

        using var forgot = await browser.GetAsync(Forgot);
        var fields = await ReadHiddenFieldsAsync(forgot);
        fields["Email"] = "different@example.test";
        using var limited = await PostAsync(browser, Forgot, fields);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        using var reset = await browser.GetAsync(retry.PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
    }

    [PostgresFact]
    public async Task Recovery_PreventsStaleAuthorizationCreationAndInvalidatesAnInFlightRefresh()
    {
        var pause = new HoldAccountLockQuery();
        var holdRefresh = new HoldRefresh();
        var mail = new CapturingMail();
        await using var test = await StartAsync(mail, pause, holdRefresh: holdRefresh);
        using var browser = test.Browser();
        using var recoveryBrowser = test.Browser();
        using var api = test.Api();
        await SignInAsync(browser, Email, oldPassword);
        var original = await IssueTokensAsync(browser, api, "openid offline_access");

        await RequestLinkAsync(recoveryBrowser, Email);
        var link = ExtractLink(await mail.NextAsync());
        using var page = await recoveryBrowser.GetAsync(link.PathAndQuery);
        var form = await ReadHiddenFieldsAsync(page);
        SetPassword(form, newPassword);
        pause.Arm();
        var request = browser.GetAsync(AuthorizationRequest(Scopes.OpenId).Path);
        var refresh = RefreshAsync(api, original);
        try
        {
            await Task.WhenAll(pause.Reached.Task, holdRefresh.Reached.Task).WaitAsync(Deadline);
            using var finished = await PostAsync(recoveryBrowser, Reset, form);
            Assert.Equal(HttpStatusCode.Redirect, finished.StatusCode);
        }
        finally
        {
            pause.Release.TrySetResult();
            holdRefresh.Release.TrySetResult();
        }

        using var authorization = await request;
        var query = QueryHelpers.ParseQuery(authorization.Headers.Location!.Query);
        Assert.Equal(Errors.AccessDenied, query[Parameters.Error]);
        Assert.False(query.ContainsKey(Parameters.Code));
        using var refreshResponse = await refresh;
        if (refreshResponse.IsSuccessStatusCode)
        {
            var successor = await refreshResponse.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(HttpStatusCode.Unauthorized, await ReadProfileAsync(api, successor));
            using var refreshSuccessor = await RefreshAsync(api, successor);
            await AssertInvalidGrantAsync(refreshSuccessor);
        }
        else
        {
            await AssertInvalidGrantAsync(refreshResponse);
        }

        using var fresh = test.Browser();
        await SignInAsync(fresh, Email, newPassword);
        Assert.Equal(HttpStatusCode.OK, await ReadProfileAsync(api, await IssueTokensAsync(fresh, api, Scopes.OpenId)));
    }

    [PostgresFact]
    public async Task MobileRegistration_VerifiesEmailBeforeCreatingTheAccountAndPreservesDuplicateCredentials()
    {
        var mail = new CapturingMail();
        await using var test = await StartAsync(mail, mobile: true);
        using var app = test.Api();
        const string email = "new-mobile@example.test";
        using var accepted = await app.PostAsJsonAsync("/v1/auth/registration/request", new { email });
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var link = ReadEmailLink(await mail.NextAsync());
        Assert.Equal("/mobile/account/register/complete", link.AbsolutePath);
        Assert.Equal(new Uri(TestIssuer).Authority, link.Authority);
        var proof = QueryHelpers.ParseQuery(link.Query)["proof"].ToString();
        Assert.NotEmpty(proof);

        using var otherDevice = test.Api();
        using var preview = await otherDevice.GetAsync(link.PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.True(preview.Headers.CacheControl?.NoStore);
        Assert.Equal("no-referrer", preview.Headers.GetValues("Referrer-Policy").Single());
        Assert.DoesNotContain(proof, await preview.Content.ReadAsStringAsync());
        using var before = await app.PostAsJsonAsync("/v1/auth/sessions", new { email, password = oldPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, before.StatusCode);

        using var bad = await otherDevice.PostAsJsonAsync("/v1/auth/registration/complete", new { proof = "invalid", password = oldPassword });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        using var created = await otherDevice.PostAsJsonAsync("/v1/auth/registration/complete", new { proof, password = oldPassword });
        Assert.Equal(HttpStatusCode.NoContent, created.StatusCode);
        using var duplicate = await app.PostAsJsonAsync("/v1/auth/registration/complete", new { proof, password = newPassword });
        Assert.Equal(HttpStatusCode.NoContent, duplicate.StatusCode);
        using var replaced = await app.PostAsJsonAsync("/v1/auth/sessions", new { email, password = newPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, replaced.StatusCode);
        var credentials = await MobileSignInAsync(app, email, oldPassword);
        Assert.Equal(HttpStatusCode.OK, await MobileProfileAsync(app, credentials));
    }

    [PostgresFact]
    public async Task MobileRecovery_UsesTheEmailLinkAndRevokesBothChannelsOnExplicitCompletion()
    {
        var mail = new CapturingMail();
        await using var test = await StartAsync(mail, mobile: true);
        using var api = test.Api();
        using var browser = test.Browser();
        await SignInAsync(browser, Email, oldPassword);
        var web = await IssueTokensAsync(browser, api, "openid offline_access");
        var mobile = await MobileSignInAsync(api, Email, oldPassword);
        var other = await MobileSignInAsync(api, OtherEmail, oldPassword);
        using var accepted = await api.PostAsJsonAsync("/v1/auth/password-recovery/request", new { email = Email });
        using var unknown = await api.PostAsJsonAsync("/v1/auth/password-recovery/request", new { email = "absent@example.test" });
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        Assert.Equal(accepted.StatusCode, unknown.StatusCode);
        Assert.Equal(await accepted.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
        var link = ReadEmailLink(await mail.NextAsync());
        Assert.Equal("/mobile/account/reset-password", link.AbsolutePath);
        Assert.Equal(new Uri(TestIssuer).Authority, link.Authority);
        var query = QueryHelpers.ParseQuery(link.Query);
        var userId = Guid.Parse(query["userId"].ToString());
        var proof = query["proof"].ToString();

        using var otherDevice = test.Api();
        using var scanned = await otherDevice.GetAsync(link.PathAndQuery);
        Assert.Equal(HttpStatusCode.OK, scanned.StatusCode);
        Assert.Equal("no-referrer", scanned.Headers.GetValues("Referrer-Policy").Single());
        Assert.DoesNotContain(proof, await scanned.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, await MobileProfileAsync(api, mobile));
        using var wrongUser = await otherDevice.PostAsJsonAsync("/v1/auth/password-recovery/complete",
            new { userId = test.OtherUserId, proof, newPassword });
        Assert.Equal(HttpStatusCode.BadRequest, wrongUser.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await ReadProfileAsync(api, web));

        using var reset = await otherDevice.PostAsJsonAsync("/v1/auth/password-recovery/complete", new { userId, proof, newPassword });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        using var used = await otherDevice.PostAsJsonAsync("/v1/auth/password-recovery/complete", new { userId, proof, newPassword });
        Assert.Equal(HttpStatusCode.BadRequest, used.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await MobileProfileAsync(api, mobile));
        Assert.Equal(HttpStatusCode.Unauthorized, await ReadProfileAsync(api, web));
        Assert.Equal(HttpStatusCode.OK, await MobileProfileAsync(api, other));
        using var rejected = await api.PostAsJsonAsync("/v1/auth/sessions", new { email = Email, password = oldPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        var problem = await rejected.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Invalid email or password.", problem.GetProperty("title").GetString());
        Assert.False(problem.TryGetProperty("accessToken", out _));
        Assert.False(problem.TryGetProperty("refreshToken", out _));
        var fresh = await MobileSignInAsync(api, Email, newPassword);
        Assert.Equal(HttpStatusCode.OK, await MobileProfileAsync(api, fresh));
    }

    private static async Task<MobileSessionCredentials> MobileSignInAsync(HttpClient client, string email, string password)
    {
        using var response = await client.PostAsJsonAsync("/v1/auth/sessions", new { email, password });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MobileSessionCredentials>())!;
    }

    [PostgresFact]
    public async Task MobileSignIn_WhenPasswordResetCommitsBeforeTheAccountLock_RejectsTheOldPassword()
    {
        var mail = new CapturingMail();
        var pause = new HoldAccountLockQuery();
        await using var test = await StartAsync(mail, pause, mobile: true);
        using var api = test.Api();
        using var requested = await api.PostAsJsonAsync("/v1/auth/password-recovery/request", new { email = Email });
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var link = ReadEmailLink(await mail.NextAsync());
        var query = QueryHelpers.ParseQuery(link.Query);
        var userId = Guid.Parse(query["userId"].ToString());
        var proof = query["proof"].ToString();

        pause.Arm();
        var staleLogin = api.PostAsJsonAsync("/v1/auth/sessions", new { email = Email, password = oldPassword });
        try
        {
            await pause.Reached.Task.WaitAsync(Deadline);
            using var reset = await api.PostAsJsonAsync("/v1/auth/password-recovery/complete", new { userId, proof, newPassword });
            Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        }
        finally
        {
            pause.Release.TrySetResult();
        }

        using var rejected = await staleLogin.WaitAsync(Deadline);
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        Assert.False(rejected.Headers.Contains("Set-Cookie"));
        var problem = await rejected.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Invalid email or password.", problem.GetProperty("title").GetString());
        Assert.False(problem.TryGetProperty("accessToken", out _));
        Assert.False(problem.TryGetProperty("refreshToken", out _));
        await using var scope = test.App!.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(0L, await db.Database.SqlQuery<long>($"""SELECT count(*) AS "Value" FROM "MobileSessions" """).SingleAsync());

        var fresh = await MobileSignInAsync(api, Email, newPassword);
        Assert.Equal(HttpStatusCode.OK, await MobileProfileAsync(api, fresh));
    }

    [PostgresFact]
    public async Task MobileRecovery_WhenProofExpired_RejectsCompletionWithoutRevokingTheSession()
    {
        var mail = new CapturingMail();
        await using var test = await StartAsync(mail, tokenLifetime: TimeSpan.FromTicks(-1), mobile: true);
        using var api = test.Api();
        var mobile = await MobileSignInAsync(api, Email, oldPassword);
        using var accepted = await api.PostAsJsonAsync("/v1/auth/password-recovery/request", new { email = Email });
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var query = QueryHelpers.ParseQuery(ReadEmailLink(await mail.NextAsync()).Query);
        using var expired = await api.PostAsJsonAsync("/v1/auth/password-recovery/complete", new
        {
            userId = Guid.Parse(query["userId"].ToString()),
            proof = query["proof"].ToString(),
            newPassword
        });
        Assert.Equal(HttpStatusCode.BadRequest, expired.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await MobileProfileAsync(api, mobile));
    }

    private static async Task<HttpStatusCode> MobileProfileAsync(HttpClient client, MobileSessionCredentials credentials)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credentials.AccessToken);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private async Task<RecoveryHost> StartAsync(CapturingMail mail, IInterceptor? interceptor = null,
        TimeSpan? tokenLifetime = null, HoldRefresh? holdRefresh = null, int? requestsPerIp = null, bool mobile = false)
    {
        var test = new RecoveryHost();
        try
        {
            var builder = CreateBuilder(test.Certificate, "password_recovery_test", interceptor);
            builder.Configuration["Auth:PasswordRecovery:Enabled"] = "true";
            if (mobile)
            {
                builder.Configuration["Auth:Mobile:IssuanceEnabled"] = "true";
                builder.Configuration["Auth:Mobile:ValidationEnabled"] = "true";
                builder.Configuration["Auth:Mobile:AccountLinksEnabled"] = "true";
                builder.Configuration["Auth:Registration:Enabled"] = "true";
            }

            if (requestsPerIp is { } limit)
            {
                builder.Configuration["Auth:PasswordRecovery:RequestsPerIpPerMinute"] = limit.ToString();
            }

            builder.Configuration["Auth:Registration:SmtpHost"] = "smtp.example.test";
            builder.Configuration["Auth:Registration:SmtpUsername"] = "test";
            builder.Configuration["Auth:Registration:SmtpPassword"] = NewPassword();
            builder.Configuration["Auth:Registration:FromAddress"] = "fanverse@example.test";
            builder.Configuration["Auth:DataProtection:KeysPath"] = test.Directory.FullName;
            builder.Configuration["Auth:DataProtection:CertificatePath"] = test.CertificatePath;
            builder.Configuration["Auth:DataProtection:CertificatePassword"] = test.CertificatePassword;
            builder.Services.AddAccountRegistration(builder.Configuration, builder.Environment);
            builder.Services.AddPasswordRecovery(builder.Configuration);
            if (tokenLifetime is { } lifetime)
            {
                builder.Services.Configure<PasswordRecoveryTokenOptions>(options => options.TokenLifespan = lifetime);
            }

            builder.Services.AddSingleton<IAccountEmailSender>(mail);
            builder.Services.Configure<IdentityOptions>(options => options.SignIn.RequireConfirmedEmail = true);
            if (holdRefresh is not null)
            {
                builder.Services.AddOpenIddict().AddServer(options =>
                    options.AddEventHandler<OpenIddictServerEvents.HandleTokenRequestContext>(handler => handler
                        .SetOrder(OpenIddictServerHandlers.Exchange.AttachPrincipal.Descriptor.Order + 2_000)
                        .UseInlineHandler(holdRefresh.PauseAsync)));
            }

            var app = test.App = builder.Build();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseRateLimiter();
            app.MapControllers();

            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                Assert.True(await db.Database.EnsureCreatedAsync());
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                foreach (var email in new[] { Email, OtherEmail, Unconfirmed })
                {
                    var user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = email != Unconfirmed };
                    Assert.True((await users.CreateAsync(user, oldPassword)).Succeeded);
                    if (email == OtherEmail)
                    {
                        test.OtherUserId = user.Id;
                    }
                }

                var clients = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
                await clients.CreateAsync(new OpenIddictApplicationDescriptor
                {
                    ClientId = ClientId,
                    ApplicationType = ApplicationTypes.Native,
                    ClientType = ClientTypes.Public,
                    ConsentType = ConsentTypes.Implicit,
                    RedirectUris = { new Uri(Callback) },
                    Permissions =
                    {
                        Permissions.Endpoints.Authorization, Permissions.Endpoints.Token, Permissions.GrantTypes.AuthorizationCode,
                        Permissions.GrantTypes.RefreshToken, Permissions.ResponseTypes.Code
                    }
                });
            }

            await app.StartAsync();
            return test;
        }
        catch
        {
            await test.DisposeAsync();
            throw;
        }
    }

    private static async Task<string> RequestLinkAsync(HttpClient browser, string email)
    {
        using var page = await browser.GetAsync(Forgot);
        var fields = await ReadHiddenFieldsAsync(page);
        fields["Email"] = email;
        using var response = await PostAsync(browser, Forgot, fields).WaitAsync(Deadline);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(Forgot + "/check-email", response.Headers.Location?.OriginalString);
        using var confirmation = await browser.GetAsync(response.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        return await confirmation.Content.ReadAsStringAsync();
    }

    private static Uri ExtractLink(MailMessage message)
    {
        var link = ReadEmailLink(message);
        Assert.Equal(new Uri(TestIssuer).Authority, link.Authority);
        Assert.Equal(Reset, link.AbsolutePath);
        return link;
    }

    private static Uri ReadEmailLink(MailMessage message) =>
        new(Assert.Single(message.Text.Split('\n'), line => line.StartsWith("https://", StringComparison.Ordinal)));

    private static void SetPassword(Dictionary<string, string> form, string password)
    {
        form["Password"] = password;
        form["ConfirmPassword"] = password;
    }

    private static async Task SignInAsync(HttpClient browser, string email, string password, HttpStatusCode expected = HttpStatusCode.Redirect)
    {
        using var page = await browser.GetAsync("/account/login?returnUrl=%2Fconnect%2Fauthorize");
        var fields = await ReadHiddenFieldsAsync(page);
        fields["Email"] = email;
        fields["Password"] = password;
        using var response = await PostAsync(browser, "/account/login", fields);
        Assert.Equal(expected, response.StatusCode);
    }

    private static (string Path, string Verifier) AuthorizationRequest(string scopes)
    {
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        return (QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>
        {
            [Parameters.ClientId] = ClientId,
            [Parameters.RedirectUri] = Callback,
            [Parameters.ResponseType] = ResponseTypes.Code,
            [Parameters.Scope] = scopes,
            [Parameters.CodeChallengeMethod] = CodeChallengeMethods.Sha256,
            [Parameters.CodeChallenge] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
        }), verifier);
    }

    private static async Task<(string Code, string Verifier)> GetCodeAsync(HttpClient browser, string scopes)
    {
        var (path, verifier) = AuthorizationRequest(scopes);
        using var response = await browser.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(Callback, response.Headers.Location!.GetLeftPart(UriPartial.Path));
        var code = QueryHelpers.ParseQuery(response.Headers.Location.Query)[Parameters.Code].ToString();
        Assert.NotEmpty(code);
        return (code, verifier);
    }

    private static async Task<JsonElement> IssueTokensAsync(HttpClient browser, HttpClient api, string scopes)
    {
        using var exchange = await ExchangeAsync(api, await GetCodeAsync(browser, scopes));
        Assert.Equal(HttpStatusCode.OK, exchange.StatusCode);
        return await exchange.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Task<HttpResponseMessage> ExchangeAsync(HttpClient api, (string Code, string Verifier) code) =>
        PostAsync(api, "/connect/token", new()
        {
            [Parameters.GrantType] = GrantTypes.AuthorizationCode,
            [Parameters.ClientId] = ClientId,
            [Parameters.RedirectUri] = Callback,
            [Parameters.Code] = code.Code,
            [Parameters.CodeVerifier] = code.Verifier
        });

    private static Task<HttpResponseMessage> RefreshAsync(HttpClient api, JsonElement tokens) =>
        PostAsync(api, "/connect/token", new()
        {
            [Parameters.GrantType] = GrantTypes.RefreshToken,
            [Parameters.ClientId] = ClientId,
            [Parameters.RefreshToken] = tokens.GetProperty(Parameters.RefreshToken).GetString()!
        });

    private static async Task AssertInvalidGrantAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(Errors.InvalidGrant, (await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty(Parameters.Error).GetString());
    }

    private static async Task<HttpStatusCode> ReadProfileAsync(HttpClient api, JsonElement tokens)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.GetProperty(Parameters.AccessToken).GetString());
        using var response = await api.SendAsync(request);
        return response.StatusCode;
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string route, Dictionary<string, string> fields)
    {
        using var content = new FormUrlEncodedContent(fields);
        return await client.PostAsync(route, content);
    }

    private static string NewPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) + "a!";

    private sealed class RecoveryHost : IAsyncDisposable
    {
        public RecoveryHost() =>
            File.WriteAllBytes(CertificatePath, Certificate.Export(X509ContentType.Pfx, CertificatePassword));

        public DirectoryInfo Directory { get; } = System.IO.Directory.CreateTempSubdirectory("fanverse-recovery-test-");
        public X509Certificate2 Certificate { get; } = CreateCertificate(X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable);
        public string CertificatePassword { get; } = NewPassword();
        public string CertificatePath => Path.Combine(Directory.FullName, "protection.pfx");
        public WebApplication App { get; set; } = null!;
        public Guid OtherUserId { get; set; }

        public HttpClient Browser() => CreateClient(GetAddress(App), Certificate, useCookies: true);
        public HttpClient Api() => CreateClient(GetAddress(App), Certificate, useCookies: false);

        public async ValueTask DisposeAsync()
        {
            if (App is not null)
            {
                await App.DisposeAsync();
            }

            Certificate.Dispose();
            foreach (var file in Directory.EnumerateFiles())
            {
                file.Delete();
            }

            Directory.Delete();
        }
    }

    private sealed record MailMessage(string Address, string Subject, string Text);

    private sealed class CapturingMail : IAccountEmailSender
    {
        private readonly Channel<MailMessage> messages = Channel.CreateUnbounded<MailMessage>();
        private readonly TaskCompletionSource resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int sent;
        public bool PauseFirstMessage { get; init; }
        public bool FailFirstMessage { get; init; }

        public async Task SendAsync(string address, string subject, string text, CancellationToken cancellationToken)
        {
            await messages.Writer.WriteAsync(new MailMessage(address, subject, text), cancellationToken);
            var firstMessage = Interlocked.Increment(ref sent) == 1;
            if (firstMessage && FailFirstMessage)
            {
                throw new IOException("Test mail delivery failure.");
            }

            if (firstMessage && PauseFirstMessage)
            {
                await resume.Task.WaitAsync(cancellationToken);
            }
        }

        public Task<MailMessage> NextAsync() => messages.Reader.ReadAsync().AsTask().WaitAsync(Deadline);

        public void Resume() => resume.TrySetResult();
    }

    private sealed class RevocationFault : DbCommandInterceptor
    {
        private int armed;
        public void Arm() => Volatile.Write(ref armed, 1);

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE \"OpenIddictAuthorizations\"", StringComparison.Ordinal) &&
                Interlocked.Exchange(ref armed, 0) == 1)
            {
                throw new TimeoutException("Test revocation write fault.");
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class HoldAccountLockQuery : DbCommandInterceptor
    {
        private int armed;
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Arm() => Volatile.Write(ref armed, 1);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal) &&
                Interlocked.Exchange(ref armed, 0) == 1)
            {
                Reached.TrySetResult();
                await Release.Task.WaitAsync(Deadline, cancellationToken);
            }

            return result;
        }
    }

    private sealed class HoldRefresh
    {
        private int paused;
        public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask PauseAsync(OpenIddictServerEvents.HandleTokenRequestContext context)
        {
            if (context.Request.IsRefreshTokenGrantType() && Interlocked.Exchange(ref paused, 1) == 0)
            {
                Reached.TrySetResult();
                await Release.Task.WaitAsync(Deadline, context.CancellationToken);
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
}
