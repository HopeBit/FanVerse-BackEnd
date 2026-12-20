using System.Net;
using System.Text.RegularExpressions;
using FanVerse.Api.Features.Authentication.Registration;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FanVerse.IntegrationTests.Fixtures.HttpsTestApp;

namespace FanVerse.IntegrationTests.Features.Authentication.Registration;

public sealed class RegistrationRateLimitTests
{
    [PostgresFact]
    public async Task Registration_WithSharedIp_LimitsResendsAndKeepsCompletionAvailable()
    {
        using var certificate = CreateCertificate();
        var builder = CreateBuilder(certificate, "fanverse_registration_limit");
        builder.Configuration["Auth:Registration:Enabled"] = "true";
        builder.Configuration["Auth:Registration:SmtpHost"] = "smtp.example.test";
        builder.Configuration["Auth:Registration:SmtpUsername"] = "test";
        builder.Configuration["Auth:Registration:SmtpPassword"] = "test";
        builder.Configuration["Auth:Registration:FromAddress"] = "fanverse@example.test";
        builder.Configuration["Auth:Registration:RequestsPerIpPerMinute"] = "5";
        builder.Services.AddAccountRegistration(builder.Configuration, builder.Environment);
        var sender = new CapturingSender();
        builder.Services.AddSingleton<IRegistrationEmailSender>(sender);

        await using var app = builder.Build();
        app.UseRateLimiter();
        app.MapControllers();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.True(await db.Database.EnsureCreatedAsync());
        }

        await app.StartAsync();
        using var browser = CreateClient(GetAddress(app), certificate, useCookies: true);
        using var otherBrowser = CreateClient(GetAddress(app), certificate, useCookies: true);
        const string register = "/account/register";
        const string email = "new@example.test";
        var startFields = await ReadFormAsync(browser, register);
        var otherFields = await ReadFormAsync(otherBrowser, register);

        foreach (var address in new[] { email, email, email, email.ToUpperInvariant() })
        {
            startFields["Email"] = address;
            using var response = await SubmitAsync(browser, register, startFields);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal("/account/register/check-email", response.Headers.Location?.OriginalString);
        }

        Assert.Equal(3, sender.Messages.Count(message => message.Address == email));
        Assert.Equal(3, sender.Messages.Count);
        otherFields["Email"] = "other@example.test";
        using var otherResponse = await SubmitAsync(otherBrowser, register, otherFields);
        Assert.Equal(HttpStatusCode.Redirect, otherResponse.StatusCode);
        Assert.Equal("other@example.test", sender.Messages.Last().Address);

        startFields["Email"] = "over-limit@example.test";
        using var throttled = await SubmitAsync(browser, register, startFields);
        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
        Assert.Equal(4, sender.Messages.Count);

        var completeFields = await ReadFormAsync(browser, sender.Messages.First().Link.PathAndQuery);
        completeFields["Password"] = "Verified-password-47!";
        completeFields["ConfirmPassword"] = completeFields["Password"];
        using var completed = await SubmitAsync(browser, "/account/register/complete", completeFields);
        Assert.Equal(HttpStatusCode.Redirect, completed.StatusCode);
        Assert.Equal("/account/register/completed", completed.Headers.Location?.OriginalString);
        await using var finalScope = app.Services.CreateAsyncScope();
        var users = finalScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = Assert.Single(await users.Users.ToListAsync());
        Assert.Equal(email, user.Email);
        Assert.True(user.EmailConfirmed);
    }

    private static async Task<Dictionary<string, string>> ReadFormAsync(HttpClient browser, string path)
    {
        using var response = await browser.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        return Regex.Matches(html, """<input[^>]*name="([^"]+)"[^>]*value="([^"]*)"[^>]*>""")
            .ToDictionary(match => match.Groups[1].Value, match => WebUtility.HtmlDecode(match.Groups[2].Value));
    }

    private static async Task<HttpResponseMessage> SubmitAsync(HttpClient browser, string path,
        Dictionary<string, string> fields)
    {
        using var content = new FormUrlEncodedContent(fields);
        return await browser.PostAsync(path, content);
    }

    private sealed class CapturingSender : IRegistrationEmailSender
    {
        public List<(string Address, Uri Link)> Messages { get; } = [];

        public Task SendAsync(string address, Uri verificationLink, CancellationToken cancellationToken)
        {
            Messages.Add((address, verificationLink));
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
