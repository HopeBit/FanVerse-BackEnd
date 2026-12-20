using FanVerse.Application.Features.Authorization;
using FanVerse.Infrastructure.Features.Authentication.AccountSessions;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FanVerse.Infrastructure.Features.Authentication.Mobile.Sessions;

public sealed class MobileAccountCredentials(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    MobilePasswordWork passwordWork,
    ILogger<MobileAccountCredentials> logger)
{
    private static readonly string FanRole = FanVerseRoles.Fan.ToUpperInvariant();

    internal async Task<Guid?> FindCandidateAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        var candidate = await db.Users.Where(user => user.NormalizedEmail == normalizedEmail)
            .Select(user => (Guid?)user.Id).SingleOrDefaultAsync(cancellationToken);
        return candidate;
    }

    internal async Task<ApplicationUser?> VerifyForUpdateAsync(Guid userId, string normalizedEmail, string password,
        CancellationToken cancellationToken)
    {
        var user = (await AccountSessionStore.UserForUpdate(db, userId).ToListAsync(cancellationToken)).SingleOrDefault();
        if (user is null || user.NormalizedEmail != normalizedEmail || !await IsEligibleAsync(user, cancellationToken))
        {
            passwordWork.Check(password);
            return null;
        }

        var result = await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            logger.LogWarning("Mobile password verification triggered account lockout.");
        }
        return result.Succeeded ? user : null;
    }

    public async Task<(Guid UserId, string SecurityStamp)?> VerifyAsync(string email, string password,
        CancellationToken cancellationToken)
    {
        var normalized = users.NormalizeEmail(email)!;
        if (await FindCandidateAsync(normalized, cancellationToken) is not { } userId)
        {
            passwordWork.Check(password);
            return null;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var user = await VerifyForUpdateAsync(userId, normalized, password, cancellationToken);
        var stamp = user is null ? null : await users.GetSecurityStampAsync(user);
        await transaction.CommitAsync(cancellationToken);
        return user is not null && stamp is { Length: > 0 } ? (user.Id, stamp) : null;
    }

    public async Task<bool> IsEligibleAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        user is { EmailConfirmed: true, TwoFactorEnabled: false, PasswordHash.Length: > 0 } &&
        !await users.IsLockedOutAsync(user) &&
        !await RestrictedRoles(user.Id).AnyAsync(cancellationToken);

    public Task<bool> CanAccessAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.AsNoTracking().AnyAsync(user => user.Id == userId && user.EmailConfirmed &&
            !user.TwoFactorEnabled && user.PasswordHash != null &&
            !db.UserRoles.Any(member => member.UserId == user.Id &&
                !db.Roles.Any(role => role.Id == member.RoleId && role.NormalizedName == FanRole)), cancellationToken);

    private IQueryable<IdentityUserRole<Guid>> RestrictedRoles(Guid userId) =>
        db.UserRoles.Where(member => member.UserId == userId &&
            !db.Roles.Any(role => role.Id == member.RoleId && role.NormalizedName == FanRole));
}
