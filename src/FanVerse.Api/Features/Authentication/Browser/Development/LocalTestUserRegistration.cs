using FanVerse.Infrastructure.Features.Authentication.Identity;
using Microsoft.AspNetCore.Identity;
using Npgsql;

namespace FanVerse.Api.Features.Authentication.Browser.Development;

internal static class LocalTestUserRegistration
{
    public static async Task RegisterAsync(IServiceProvider services, string connectionString, string? password)
    {
        var connection = new NpgsqlConnectionStringBuilder(connectionString);
        if (connection.Database != "fanverse_dev" || connection.Host is not ("127.0.0.1" or "localhost" or "::1"))
        {
            throw new InvalidOperationException("Local test user registration requires fanverse_dev on a loopback address.");
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("Set Auth__LocalTestPassword before registering the local test user.");
        }

        const string email = "fanverse-test@example.test";
        await using var scope = services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var existingUser = await userManager.FindByEmailAsync(email);
        if (existingUser is not null)
        {
            if (!await userManager.CheckPasswordAsync(existingUser, password))
            {
                throw new InvalidOperationException("The local test account already exists with different credentials.");
            }

            return;
        }

        var user = new ApplicationUser { UserName = email, Email = email };
        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            var errorCodes = string.Join(", ", result.Errors.Select(error => error.Code));
            throw new InvalidOperationException($"Local test user registration failed ({errorCodes}).");
        }
    }
}
