using FanVerse.Application.Features.Authentication.Mobile.Sessions;
using FanVerse.Infrastructure.Features.Authentication.Identity;

namespace FanVerse.Infrastructure.Features.Authentication.Mobile.Sessions;

internal sealed class MobileSession
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public ApplicationUser User { get; init; } = null!;
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset AbsoluteExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevocationReason { get; set; }
}

internal sealed class MobileSessionToken
{
    public Guid Id { get; init; }
    public Guid SessionId { get; init; }
    public MobileSession Session { get; init; } = null!;
    public MobileCredentialKind Kind { get; init; }
    public byte[] Digest { get; init; } = null!;
    public DateTimeOffset IssuedAt { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? ConsumedAt { get; set; }
    public long? Generation { get; init; }
}
