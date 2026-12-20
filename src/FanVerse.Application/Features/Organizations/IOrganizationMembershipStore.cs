using FanVerse.Domain.Features.Organizations;

namespace FanVerse.Application.Features.Organizations;

public interface IOrganizationMembershipStore
{
    Task<bool> HasActiveRoleAsync(Guid organizationId, Guid userId, OrganizationRole role,
        CancellationToken cancellationToken);
}
