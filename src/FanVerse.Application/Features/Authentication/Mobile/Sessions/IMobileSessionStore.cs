namespace FanVerse.Application.Features.Authentication.Mobile.Sessions;

public interface IMobileSessionStore
{
    Task<MobileSessionCredentials?> SignInAsync(string email, string password, CancellationToken cancellationToken);
    Task<Guid?> FindAuthenticatedUserAsync(byte[] accessDigest, CancellationToken cancellationToken);
    Task<MobileSessionCredentials?> RefreshAsync(byte[] refreshDigest, CancellationToken cancellationToken);
    Task RevokeAsync(byte[] refreshDigest, CancellationToken cancellationToken);
    Task<bool> RevokeAllAsync(Guid userId, byte[] accessDigest, string password, CancellationToken cancellationToken);
}
