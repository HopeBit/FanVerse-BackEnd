using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Features.Authentication.Registration;
using FanVerse.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FanVerse.IntegrationTests.Fixtures.HttpsTestApp;

namespace FanVerse.IntegrationTests.Features.Authentication.Registration;

public sealed class IdentityAccountCreatorTests
{
    [PostgresFact]
    public async Task Create_WhenEmailAlreadyExists_PreservesTheConfirmedAccountAndPassword()
    {
        const string email = "new@example.test";
        const string originalPassword = "Original-password-28!";
        const string duplicatePassword = "Duplicate-password-91!";

        using var certificate = CreateCertificate();
        var builder = CreateBuilder(certificate, "fanverse_registration_test");
        builder.Services.AddScoped<IdentityAccountCreator>();
        await using var app = builder.Build();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.True(await db.Database.EnsureCreatedAsync());
            var creator = scope.ServiceProvider.GetRequiredService<IdentityAccountCreator>();
            Assert.True((await creator.CreateAsync(email, originalPassword)).Succeeded);
        }

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var creator = scope.ServiceProvider.GetRequiredService<IdentityAccountCreator>();
            Assert.True((await creator.CreateAsync(email.ToUpperInvariant(), duplicatePassword)).Succeeded);
        }

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var account = Assert.Single(await users.Users.ToListAsync());
            Assert.Equal(email, account.Email);
            Assert.True(account.EmailConfirmed);
            Assert.Empty(await users.GetRolesAsync(account));
            Assert.True(await users.CheckPasswordAsync(account, originalPassword));
            Assert.False(await users.CheckPasswordAsync(account, duplicatePassword));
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
