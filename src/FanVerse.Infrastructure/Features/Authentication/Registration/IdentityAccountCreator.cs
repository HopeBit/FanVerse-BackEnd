using FanVerse.Infrastructure.Features.Authentication.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FanVerse.Infrastructure.Features.Authentication.Registration;

public sealed class IdentityAccountCreator(UserManager<ApplicationUser> users)
{
    public async Task<IdentityResult> CreateAsync(string verifiedEmail, string password)
    {
        var user = new ApplicationUser
        {
            UserName = Guid.NewGuid().ToString("N"),
            Email = verifiedEmail,
            EmailConfirmed = true
        };

        try
        {
            var result = await users.CreateAsync(user, password);
            return result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.DuplicateEmail))
                ? IdentityResult.Success
                : result;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "EmailIndex" })
        {
            return IdentityResult.Success;
        }
    }
}
