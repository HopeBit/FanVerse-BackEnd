using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using FanVerse.Api.OpenApi;
using FanVerse.Application.Features.Authorization;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using static FanVerse.IntegrationTests.Fixtures.HttpsTestApp;

namespace FanVerse.IntegrationTests.Features.Profiles;

public sealed class CurrentUserProfileTests
{
    [PostgresFact]
    public async Task Profile_RequiresAnExistingAccount_AndUpdatesOnlyItsSubmittedFields()
    {
        using var certificate = CreateCertificate();
        var barrier = new ConcurrentPatchBarrier();
        var builder = CreateBuilder(certificate, "fanverse_profile_test", barrier);
        builder.Services.AddFanVerseOpenApi();
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        app.MapOpenApi();

        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.True(await db.Database.EnsureCreatedAsync());
            db.Users.AddRange(new ApplicationUser { Id = firstId }, new ApplicationUser { Id = secondId });
            await db.SaveChangesAsync();
        }

        await app.StartAsync();
        var address = GetAddress(app);
        using var anonymous = CreateClient(address, certificate, useCookies: false);
        using var first = CreateAuthenticatedClient(address, certificate, firstId);
        using var second = CreateAuthenticatedClient(address, certificate, secondId);
        using var missingAccount = CreateAuthenticatedClient(address, certificate, Guid.NewGuid());
        using var expired = CreateAuthenticatedClient(address, certificate, firstId, expired: true);
        using var wrongIssuer = CreateAuthenticatedClient(address, certificate, firstId, issuer: "https://other.example.test/");
        using var wrongAudience = CreateAuthenticatedClient(address, certificate, firstId, audience: "other-api");
        using var untrustedCertificate = CreateCertificate();
        using var untrustedSignature = CreateAuthenticatedClient(address, certificate, firstId, signingCertificate: untrustedCertificate);

        foreach (var client in new[] { anonymous, missingAccount, expired, wrongIssuer, wrongAudience, untrustedSignature })
        {
            using var read = await client.GetAsync("/v1/me");
            using var write = await PatchAsync(client, """{"locale":"en"}""");
            Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, write.StatusCode);
        }

        await AssertProfileAsync(first, firstId, null, null);
        using var initialPatch = await PatchAsync(first, """{"displayName":"  Fan One  ","locale":"en"}""");
        await AssertProfileResponseAsync(initialPatch, firstId, "Fan One", "en");
        await AssertProfileAsync(second, secondId, null, null);

        using var validPartial = await PatchAsync(first, """{"locale":"ar"}""");
        await AssertProfileResponseAsync(validPartial, firstId, "Fan One", "ar");

        var invalidPatches = new[]
        {
            "{}",
            """{"displayName":"Valid name","locale":"fr"}""",
            """{"displayName":"   "}""",
            """{"displayName":"name\u0000"}""",
            """{"displayName":null}""",
            """{"locale":1}""",
            JsonSerializer.Serialize(new { roles = new[] { FanVerseRoles.PlatformAdmin } }),
            """{"locale":"en","email":"other@example.test"}""",
            JsonSerializer.Serialize(new { userId = secondId, displayName = "Changed" }),
            JsonSerializer.Serialize(new { displayName = new string('a', 101) })
        };
        foreach (var patch in invalidPatches)
        {
            using var invalid = await PatchAsync(first, patch);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            var problem = await invalid.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(400, problem.GetProperty("status").GetInt32());
            Assert.True(problem.TryGetProperty("errors", out _));
        }

        await AssertProfileAsync(first, firstId, "Fan One", "ar");
        await AssertProfileAsync(second, secondId, null, null);

        barrier.Enabled = true;
        var responses = await Task.WhenAll(PatchAsync(first, """{"displayName":"Updated"}"""),
            PatchAsync(first, """{"locale":"en"}"""));
        barrier.Enabled = false;
        foreach (var response in responses)
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }

        using var newSession = CreateAuthenticatedClient(address, certificate, firstId);
        await AssertProfileAsync(newSession, firstId, "Updated", "en");
        await AssertProfileAsync(second, secondId, null, null);

        using var unsupported = await first.GetAsync("/v2/me");
        Assert.Equal(HttpStatusCode.NotFound, unsupported.StatusCode);
        await AssertOpenApiAsync(anonymous);
    }

    private static async Task AssertProfileAsync(HttpClient client, Guid userId, string? displayName, string? locale)
    {
        using var response = await client.GetAsync("/v1/me");
        await AssertProfileResponseAsync(response, userId, displayName, locale);
    }

    private static async Task AssertProfileResponseAsync(HttpResponseMessage response, Guid userId, string? displayName, string? locale)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, profile.EnumerateObject().Count());
        Assert.Equal(userId, profile.GetProperty("userId").GetGuid());
        Assert.Equal(displayName, profile.GetProperty("displayName").GetString());
        Assert.Equal(locale, profile.GetProperty("locale").GetString());
    }

    private static async Task<HttpResponseMessage> PatchAsync(HttpClient client, string json)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        return await client.PatchAsync("/v1/me", content);
    }

    private static async Task AssertOpenApiAsync(HttpClient client)
    {
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var components = document.GetProperty("components");
        var scheme = components.GetProperty("securitySchemes").GetProperty("Bearer");
        Assert.Equal("bearer", scheme.GetProperty("scheme").GetString());
        var path = Assert.Single(document.GetProperty("paths").EnumerateObject(),
            item => item.Name.EndsWith("/me", StringComparison.Ordinal));
        var get = path.Value.GetProperty("get");
        var patch = path.Value.GetProperty("patch");
        Assert.True(get.GetProperty("security")[0].TryGetProperty("Bearer", out _));
        Assert.True(patch.GetProperty("security")[0].TryGetProperty("Bearer", out _));
        var schema = patch.GetProperty("requestBody").GetProperty("content").GetProperty("application/json").GetProperty("schema");
        if (schema.TryGetProperty("$ref", out var reference))
        {
            var schemaName = reference.GetString()!.Split('/')[^1];
            schema = components.GetProperty("schemas").GetProperty(schemaName);
        }

        Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(1, schema.GetProperty("minProperties").GetInt32());
        var fields = schema.GetProperty("properties");
        Assert.Equal("string", fields.GetProperty("displayName").GetProperty("type").GetString());
        Assert.Equal("string", fields.GetProperty("locale").GetProperty("type").GetString());
    }

    private static HttpClient CreateAuthenticatedClient(string address, X509Certificate2 certificate, Guid userId,
        bool expired = false, string issuer = TestIssuer, string audience = "fanverse-api", X509Certificate2? signingCertificate = null)
    {
        var issued = DateTime.UtcNow.AddMinutes(expired ? -30 : -1);
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Claims = new Dictionary<string, object> { ["sub"] = userId.ToString() },
            TokenType = "at+jwt",
            IssuedAt = issued,
            NotBefore = issued,
            Expires = issued.AddMinutes(15),
            SigningCredentials = new X509SigningCredentials(signingCertificate ?? certificate, SecurityAlgorithms.RsaSha256)
        });
        var client = CreateClient(address, certificate, useCookies: false);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private sealed class ConcurrentPatchBarrier : DbCommandInterceptor
    {
        private readonly TaskCompletionSource bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int count;

        public bool Enabled { get; set; }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Enabled && command.CommandText.StartsWith("UPDATE \"AspNetUsers\"", StringComparison.Ordinal))
            {
                if (Interlocked.Increment(ref count) == 2)
                {
                    bothArrived.TrySetResult();
                }

                await bothArrived.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }

            return result;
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
