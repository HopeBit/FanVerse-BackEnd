using System.Data;
using FanVerse.Application.Features.Profiles;
using FanVerse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FanVerse.Infrastructure.Features.Profiles;

public sealed class EfUserProfileStore(ApplicationDbContext db) : IUserProfileStore
{
    public Task<UserProfile?> GetAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.Where(user => user.Id == userId)
            .Select(user => new UserProfile(user.Id, user.DisplayName, user.Locale))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<UserProfile?> UpdateAsync(Guid userId, ProfilePatch patch, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var concurrencyStamp = Guid.NewGuid().ToString();
        var updated = await db.Users.Where(user => user.Id == userId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(user => user.DisplayName, user => patch.DisplayName ?? user.DisplayName)
                .SetProperty(user => user.Locale, user => patch.Locale ?? user.Locale)
                .SetProperty(user => user.ConcurrencyStamp, concurrencyStamp),
                cancellationToken);

        if (updated == 0)
        {
            return null;
        }

        var profile = await GetAsync(userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return profile;
    }
}
