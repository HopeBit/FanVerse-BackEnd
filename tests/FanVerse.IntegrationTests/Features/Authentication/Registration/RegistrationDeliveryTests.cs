using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using FanVerse.Api.Features.Authentication.Registration;
using FanVerse.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using static FanVerse.IntegrationTests.Fixtures.HttpsTestApp;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace FanVerse.IntegrationTests.Features.Authentication.Registration;

public sealed class RegistrationDeliveryTests
{
    private const string RegistrationPath = "/account/register";
    private const string Email = "new-fan@example.test";
    private const string ClientId = "registration-test";
    private const string Callback = "http://127.0.0.1:7777/callback";

    [Fact]
    public async Task Registration_WhenSmtpDoesNotOfferStartTls_ReturnsRetryableError()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var relay = RespondWithoutStartTlsAsync(listener, deadline.Token);
        using var certificate = CreateCertificate();
        var builder = CreateRegistrationBuilder(certificate, "127.0.0.1", port);
        await using var app = BuildRegistrationApp(builder);
        await app.StartAsync(deadline.Token);
        using var browser = CreateClient(GetAddress(app), certificate, useCookies: true);

        using var response = await RequestVerificationAsync(browser);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("Email delivery is temporarily unavailable.", await response.Content.ReadAsStringAsync());
        await relay;
    }

    [PostgresFact]
    public async Task Registration_WhenEmailIsVerified_AllowsSignInAndProfileAccess()
    {
        using var certificate = CreateCertificate();
        var builder = CreateRegistrationBuilder(certificate, "smtp.example.test", 587);
        var sender = new CapturingSender();
        builder.Services.AddSingleton<IRegistrationEmailSender>(sender);
        await using var app = BuildRegistrationApp(builder);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.True(await db.Database.EnsureCreatedAsync());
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
                    Permissions.Endpoints.Authorization,
                    Permissions.Endpoints.Token,
                    Permissions.GrantTypes.AuthorizationCode,
                    Permissions.ResponseTypes.Code
                }
            });
        }

        await app.StartAsync();
        using var browser = CreateClient(GetAddress(app), certificate, useCookies: true);
        using var api = CreateClient(GetAddress(app), certificate, useCookies: false);
        using var sent = await RequestVerificationAsync(browser);
        Assert.Equal(HttpStatusCode.Redirect, sent.StatusCode);
        var link = Assert.IsType<Uri>(sender.Link);
        Assert.Equal(new Uri(TestIssuer), new Uri(link.GetLeftPart(UriPartial.Authority)));

        using var verifyPage = await browser.GetAsync(link.PathAndQuery);
        var verification = await ReadHiddenFieldsAsync(verifyPage);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.False(await db.Users.AnyAsync());
        }

        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) + "a!";
        verification["Password"] = password;
        verification["ConfirmPassword"] = password;
        using var created = await PostFormAsync(browser, RegistrationPath + "/complete", verification);
        Assert.Equal("/account/register/completed", created.Headers.Location?.OriginalString);

        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var authorizePath = QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>
        {
            [Parameters.ClientId] = ClientId,
            [Parameters.RedirectUri] = Callback,
            [Parameters.ResponseType] = ResponseTypes.Code,
            [Parameters.Scope] = Scopes.OpenId,
            [Parameters.CodeChallengeMethod] = CodeChallengeMethods.Sha256,
            [Parameters.CodeChallenge] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
        });
        using var challenge = await browser.GetAsync(authorizePath);
        Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
        using var loginPage = await browser.GetAsync(challenge.Headers.Location);
        var login = await ReadHiddenFieldsAsync(loginPage);
        login["Email"] = Email;
        login["Password"] = password;
        using var signedIn = await PostFormAsync(browser, "/account/login", login);
        Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);
        using var authorization = await browser.GetAsync(authorizePath);
        Assert.Equal(Callback, authorization.Headers.Location!.GetLeftPart(UriPartial.Path));
        var code = QueryHelpers.ParseQuery(authorization.Headers.Location.Query)[Parameters.Code].ToString();
        Assert.False(string.IsNullOrEmpty(code));

        using var exchange = await PostFormAsync(api, "/connect/token", new Dictionary<string, string>
        {
            [Parameters.GrantType] = GrantTypes.AuthorizationCode,
            [Parameters.ClientId] = ClientId,
            [Parameters.RedirectUri] = Callback,
            [Parameters.Code] = code,
            [Parameters.CodeVerifier] = verifier
        });
        Assert.Equal(HttpStatusCode.OK, exchange.StatusCode);
        var tokens = await exchange.Content.ReadFromJsonAsync<JsonElement>();
        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            tokens.GetProperty(Parameters.AccessToken).GetString());
        using var profile = await api.GetAsync("/v1/me");
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
    }

    private static WebApplicationBuilder CreateRegistrationBuilder(X509Certificate2 certificate, string host, int port)
    {
        var builder = CreateBuilder(certificate, "registration_delivery");
        builder.Configuration["Auth:Registration:Enabled"] = "true";
        builder.Configuration["Auth:Registration:SmtpHost"] = host;
        builder.Configuration["Auth:Registration:SmtpPort"] = port.ToString(CultureInfo.InvariantCulture);
        builder.Configuration["Auth:Registration:SmtpUsername"] = "smtp-test";
        builder.Configuration["Auth:Registration:SmtpPassword"] = "smtp-test";
        builder.Configuration["Auth:Registration:FromAddress"] = "fanverse@example.test";
        builder.Services.Configure<IdentityOptions>(options => options.SignIn.RequireConfirmedEmail = true);
        builder.Services.AddAccountRegistration(builder.Configuration, builder.Environment);
        return builder;
    }

    private static WebApplication BuildRegistrationApp(WebApplicationBuilder builder)
    {
        var app = builder.Build();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();
        app.MapControllers();
        return app;
    }

    private static async Task<HttpResponseMessage> RequestVerificationAsync(HttpClient browser)
    {
        using var page = await browser.GetAsync(RegistrationPath);
        var fields = await ReadHiddenFieldsAsync(page);
        fields["Email"] = Email;
        return await PostFormAsync(browser, RegistrationPath, fields);
    }

    private static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client, string path, Dictionary<string, string> fields)
    {
        using var content = new FormUrlEncodedContent(fields);
        return await client.PostAsync(path, content);
    }

    private static async Task RespondWithoutStartTlsAsync(TcpListener listener, CancellationToken cancellationToken)
    {
        using var connection = await listener.AcceptTcpClientAsync(cancellationToken);
        await using var stream = connection.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        await using var writer = new StreamWriter(stream, Encoding.ASCII, leaveOpen: true) { NewLine = "\r\n", AutoFlush = true };
        await writer.WriteLineAsync("220 smtp.example.test ESMTP");
        Assert.StartsWith("EHLO ", await reader.ReadLineAsync(cancellationToken));
        await writer.WriteLineAsync("250 smtp.example.test");
        Assert.Null(await reader.ReadLineAsync(cancellationToken));
    }

    private sealed class CapturingSender : IRegistrationEmailSender
    {
        public Uri? Link { get; private set; }

        public Task SendAsync(string address, Uri verificationLink, CancellationToken cancellationToken)
        {
            Assert.Equal(Email, address);
            Link = verificationLink;
            return Task.CompletedTask;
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
