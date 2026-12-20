using FanVerse.Application.Features.Authentication.Mobile.Sessions;
using FanVerse.Application.Features.Authorization;
using FanVerse.Infrastructure.Features.Authentication.AccountSessions;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FanVerse.Infrastructure.Features.Authentication.Mobile.Sessions;

public sealed class MobileSessionStore(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    MobilePasswordWork passwordWork,
    AccountSessionStore accountSessions,
    TimeProvider clock) : IMobileSessionStore
{
    private static readonly string FanRole = FanVerseRoles.Fan.ToUpperInvariant();

    public async Task<MobileSessionCredentials?> SignInAsync(string email, string password,
        CancellationToken cancellationToken)
    {
        var normalized = users.NormalizeEmail(email);
        var candidateId = await db.Users.Where(user => user.NormalizedEmail == normalized)
            .Select(user => (Guid?)user.Id).SingleOrDefaultAsync(cancellationToken);
        if (candidateId is not { } userId)
        {
            passwordWork.Check(password);
            return null;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var user = (await AccountSessionStore.UserForUpdate(db, userId).ToListAsync(cancellationToken))
            .SingleOrDefault();
        if (user is null || user.NormalizedEmail != normalized || !await IsEligibleAsync(user, cancellationToken))
        {
            passwordWork.Check(password);
            return null;
        }

        // Verify while holding the same account lock as recovery. Identity can rehash and update
        // failure counters, so verification and issuance must see the same account version.
        var result = await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (!result.Succeeded)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var now = DatabaseTime();
        var session = new MobileSession
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CreatedAt = now,
            AbsoluteExpiresAt = now.Add(MobileCredential.SessionLifetime)
        };
        db.Add(session);
        var credentials = Issue(session, now, generation: 0);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return credentials;
    }

    public Task<Guid?> FindAuthenticatedUserAsync(byte[] accessDigest, CancellationToken cancellationToken)
    {
        var now = DatabaseTime();
        return db.Set<MobileSessionToken>().AsNoTracking()
            .Where(token => token.Digest == accessDigest && token.Kind == MobileCredentialKind.Access &&
                token.ExpiresAt > now && token.Session.AbsoluteExpiresAt > now && token.Session.RevokedAt == null &&
                token.Session.User.EmailConfirmed && !token.Session.User.TwoFactorEnabled &&
                !db.UserRoles.Any(member => member.UserId == token.Session.UserId &&
                    !db.Roles.Any(role => role.Id == member.RoleId && role.NormalizedName == FanRole)))
            .Select(token => (Guid?)token.Session.UserId).SingleOrDefaultAsync(cancellationToken);
    }

    private IQueryable<IdentityUserRole<Guid>> HasRestrictedRole(Guid userId) =>
        db.UserRoles.Where(member => member.UserId == userId &&
            !db.Roles.Any(role => role.Id == member.RoleId && role.NormalizedName == FanRole));

    private async Task<bool> IsEligibleAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        user.EmailConfirmed && !user.TwoFactorEnabled && user.PasswordHash is not null &&
        !await users.IsLockedOutAsync(user) && !await HasRestrictedRole(user.Id).AnyAsync(cancellationToken);

    public async Task<MobileSessionCredentials?> RefreshAsync(byte[] refreshDigest, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var locked = await LockRefreshAsync(refreshDigest, cancellationToken);
        var now = DatabaseTime();
        if (locked is null || !IsActive(locked, now))
        {
            return null;
        }

        var (user, session, token) = locked;
        if (token.ConsumedAt is not null)
        {
            await RevokeSessionAsync(session, now, "refresh_replay", cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        if (!await IsEligibleAsync(user, cancellationToken))
        {
            return null;
        }

        // Release the unique active-refresh slot before inserting a successor in the same transaction.
        token.ConsumedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        var credentials = Issue(session, now, token.Generation!.Value + 1);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return credentials;
    }

    public async Task RevokeAsync(byte[] refreshDigest, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var locked = await LockRefreshAsync(refreshDigest, cancellationToken);
        var now = DatabaseTime();
        if (locked is null || !IsActive(locked, now))
        {
            return;
        }

        await RevokeSessionAsync(locked.Session, now, "device_logout", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<bool> RevokeAllAsync(Guid userId, byte[] accessDigest, string password, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var user = (await AccountSessionStore.UserForUpdate(db, userId).ToListAsync(cancellationToken)).SingleOrDefault();
        if (user is null || !await IsEligibleAsync(user, cancellationToken) ||
            await FindAuthenticatedUserAsync(accessDigest, cancellationToken) != userId)
        {
            return false;
        }

        var confirmation = await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (!confirmation.Succeeded)
        {
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        var stamp = await users.UpdateSecurityStampAsync(user);
        if (!stamp.Succeeded)
        {
            return false;
        }

        await accountSessions.RevokeUserSessionsAsync(userId, "logout_all", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task PruneExpiredAsync(CancellationToken cancellationToken)
    {
        var now = DatabaseTime();
        var tokens = db.Set<MobileSessionToken>();
        var accessIds = tokens.Where(token => token.Kind == MobileCredentialKind.Access && token.ExpiresAt <= now)
            .OrderBy(token => token.ExpiresAt).ThenBy(token => token.Id).Take(500).Select(token => token.Id);
        await tokens.Where(token => accessIds.Contains(token.Id)).ExecuteDeleteAsync(cancellationToken);

        var sessions = db.Set<MobileSession>();
        var sessionIds = sessions.Where(session => session.AbsoluteExpiresAt <= now)
            .OrderBy(session => session.AbsoluteExpiresAt).ThenBy(session => session.Id).Take(500).Select(session => session.Id);
        await sessions.Where(session => sessionIds.Contains(session.Id)).ExecuteDeleteAsync(cancellationToken);
    }

    private async Task<LockedRefresh?> LockRefreshAsync(byte[] digest, CancellationToken cancellationToken)
    {
        var tokens = db.Set<MobileSessionToken>();
        var candidate = await tokens.Where(token => token.Kind == MobileCredentialKind.Refresh && token.Digest == digest)
            .Select(token => new { token.Id, token.SessionId, token.Session.UserId }).SingleOrDefaultAsync(cancellationToken);
        if (candidate is null)
        {
            return null;
        }

        var user = (await AccountSessionStore.UserForUpdate(db, candidate.UserId).ToListAsync(cancellationToken))
            .SingleOrDefault();
        if (user is null)
        {
            return null;
        }

        var sessions = await db.Set<MobileSession>().FromSqlInterpolated(
            $"""SELECT * FROM "MobileSessions" WHERE "Id" = {candidate.SessionId} AND "UserId" = {candidate.UserId} FOR UPDATE""")
            .ToListAsync(cancellationToken);
        var session = sessions.SingleOrDefault();
        if (session is null)
        {
            return null;
        }

        var token = await tokens.SingleOrDefaultAsync(token => token.Id == candidate.Id && token.SessionId == session.Id
            && token.Kind == MobileCredentialKind.Refresh && token.Digest == digest, cancellationToken);
        return token is null ? null : new LockedRefresh(user, session, token);
    }

    private static bool IsActive(LockedRefresh refresh, DateTimeOffset now) =>
        refresh.Session.RevokedAt is null && refresh.Session.AbsoluteExpiresAt > now && refresh.Token.ExpiresAt > now;

    private DateTimeOffset DatabaseTime()
    {
        // PostgreSQL timestamps are stored with microsecond precision.
        var now = clock.GetUtcNow();
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }

    private Task RevokeSessionAsync(MobileSession session, DateTimeOffset now, string reason,
        CancellationToken cancellationToken)
    {
        session.RevokedAt = now;
        session.RevocationReason = reason;
        return db.SaveChangesAsync(cancellationToken);
    }

    private MobileSessionCredentials Issue(MobileSession session, DateTimeOffset now, long generation)
    {
        var accessExpiresAt = now.Add(MobileCredential.AccessLifetime);
        if (accessExpiresAt > session.AbsoluteExpiresAt)
        {
            accessExpiresAt = session.AbsoluteExpiresAt;
        }

        var access = MobileCredential.Generate(MobileCredentialKind.Access);
        var refresh = MobileCredential.Generate(MobileCredentialKind.Refresh);
        db.AddRange(
            Token(MobileCredentialKind.Access, access, accessExpiresAt, null),
            Token(MobileCredentialKind.Refresh, refresh, session.AbsoluteExpiresAt, generation));
        return new MobileSessionCredentials(access, refresh, "Bearer",
            (int)(accessExpiresAt - now).TotalSeconds, session.AbsoluteExpiresAt);

        MobileSessionToken Token(MobileCredentialKind kind, string value, DateTimeOffset expiry, long? version) => new()
        {
            Id = Guid.NewGuid(),
            SessionId = session.Id,
            Kind = kind,
            Digest = MobileCredential.Digest(value, kind)!,
            IssuedAt = now,
            ExpiresAt = expiry,
            Generation = version
        };
    }

    private sealed record LockedRefresh(ApplicationUser User, MobileSession Session, MobileSessionToken Token);
}
