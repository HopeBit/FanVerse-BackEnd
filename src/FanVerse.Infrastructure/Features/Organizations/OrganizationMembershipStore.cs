using FanVerse.Application.Features.Organizations;
using FanVerse.Domain.Features.Organizations;
using FanVerse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FanVerse.Infrastructure.Features.Organizations;

public sealed class OrganizationMembershipStore(ApplicationDbContext db) : IOrganizationMembershipStore
{
    public Task<bool> HasActiveRoleAsync(Guid organizationId, Guid userId, OrganizationRole role,
        CancellationToken cancellationToken) =>
        db.Set<OrganizationMembership>().AnyAsync(membership =>
            membership.OrganizationId == organizationId && membership.UserId == userId &&
            membership.RevokedAt == null && membership.Roles.Any(grant => grant.Role == role && grant.RevokedAt == null),
            cancellationToken);
}
