namespace FanVerse.Domain.Features.Organizations;

public sealed class OrganizationMembershipRole
{
    internal OrganizationMembershipRole(Guid organizationId, Guid userId, OrganizationRole role)
    {
        OrganizationId = organizationId;
        UserId = userId;
        Role = role;
    }

    public Guid OrganizationId { get; }
    public Guid UserId { get; }
    public OrganizationRole Role { get; }
    public DateTimeOffset? RevokedAt { get; private set; }

    internal void Revoke(DateTimeOffset revokedAt) => RevokedAt ??= revokedAt.ToUniversalTime();

    internal void Reactivate() => RevokedAt = null;
}
