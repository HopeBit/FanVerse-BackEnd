namespace FanVerse.Application.Features.Profiles;

public interface IUserProfileStore
{
    Task<UserProfile?> GetAsync(Guid userId, CancellationToken cancellationToken);

    Task<UserProfile?> UpdateAsync(Guid userId, ProfilePatch patch, CancellationToken cancellationToken);
}
