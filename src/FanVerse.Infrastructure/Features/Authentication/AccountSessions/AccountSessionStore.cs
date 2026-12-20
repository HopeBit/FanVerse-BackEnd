using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Features.Authentication.Mobile.Sessions;
using FanVerse.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OpenIddict.EntityFrameworkCore.Models;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace FanVerse.Infrastructure.Features.Authentication.AccountSessions;

public sealed class AccountSessionStore(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    IdentityErrorDescriber errors,
    TimeProvider clock)
{
    public static bool CanRecover(ApplicationUser user) =>
        user is { EmailConfirmed: true, Email.Length: > 0, PasswordHash.Length: > 0 };

    public async ValueTask<bool> CreateAuthorizationAsync(
        Guid userId, string stamp, Func<ValueTask> createAuthorization, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var rows = await UserForUpdate(db, userId).AsNoTracking().ToListAsync(cancellationToken);
        var user = rows.SingleOrDefault();
        if (user is null || !string.Equals(user.SecurityStamp, stamp, StringComparison.Ordinal))
        {
            return false;
        }

        await createAuthorization();
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<(IdentityResult Result, string? Address)> ResetPasswordAsync(
        Guid userId, string token, string password, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var rows = await UserForUpdate(db, userId).ToListAsync(cancellationToken);
        var user = rows.SingleOrDefault();
        if (user is null || !CanRecover(user))
        {
            return (IdentityResult.Failed(errors.InvalidToken()), null);
        }

        var result = await users.ResetPasswordAsync(user, token, password);
        if (!result.Succeeded)
        {
            return (result, null);
        }

        await RevokeUserSessionsAsync(user.Id, "password_reset", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (result, user.Email);
    }

    internal async Task RevokeUserSessionsAsync(Guid userId, string reason, CancellationToken cancellationToken)
    {
        var subject = userId.ToString();
        var concurrencyToken = Guid.NewGuid().ToString();
        await db.Set<OpenIddictEntityFrameworkCoreAuthorization>()
            .Where(grant => grant.Subject == subject && grant.Status == Statuses.Valid)
            .ExecuteUpdateAsync(update => update
                .SetProperty(grant => grant.Status, Statuses.Revoked)
                .SetProperty(grant => grant.ConcurrencyToken, concurrencyToken), cancellationToken);

        var now = clock.GetUtcNow();
        await db.Set<MobileSession>().Where(session => session.UserId == userId &&
                session.RevokedAt == null && session.AbsoluteExpiresAt > now)
            .ExecuteUpdateAsync(update => update
                .SetProperty(session => session.RevokedAt, now)
                .SetProperty(session => session.RevocationReason, reason), cancellationToken);
    }

    // The authorization check reads a fresh snapshot while the reset workflow loads a tracked user for Identity validation.
    internal static IQueryable<ApplicationUser> UserForUpdate(ApplicationDbContext db, Guid userId) =>
        db.Users.FromSqlInterpolated($"""SELECT * FROM "AspNetUsers" WHERE "Id" = {userId} FOR UPDATE""");
}
