namespace FanVerse.Domain.Features.Organizations;

public sealed class OrganizationMembership
{
    private readonly List<OrganizationMembershipRole> roles = [];

    public OrganizationMembership(Guid organizationId, Guid userId)
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("An organization ID is required.", nameof(organizationId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A user ID is required.", nameof(userId));
        }

        OrganizationId = organizationId;
        UserId = userId;
    }

    public Guid OrganizationId { get; }
    public Guid UserId { get; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public IReadOnlyCollection<OrganizationMembershipRole> Roles => roles.AsReadOnly();

    public void GrantRole(OrganizationRole role)
    {
        if (!Enum.IsDefined(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role));
        }

        if (RevokedAt is not null)
        {
            throw new InvalidOperationException("Reactivate the membership before granting a role.");
        }

        var grant = roles.Find(existing => existing.Role == role);
        if (grant is null)
        {
            roles.Add(new OrganizationMembershipRole(OrganizationId, UserId, role));
            return;
        }

        grant.Reactivate();
    }

    public void RevokeRole(OrganizationRole role, DateTimeOffset revokedAt) =>
        roles.Find(grant => grant.Role == role)?.Revoke(revokedAt);

    public void Revoke(DateTimeOffset revokedAt)
    {
        RevokedAt ??= revokedAt.ToUniversalTime();
        foreach (var grant in roles)
        {
            grant.Revoke(revokedAt);
        }
    }

    public void Reactivate() => RevokedAt = null;
}
