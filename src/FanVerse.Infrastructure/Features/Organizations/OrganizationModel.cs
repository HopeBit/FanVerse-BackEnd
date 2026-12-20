using FanVerse.Domain.Features.Organizations;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using Microsoft.EntityFrameworkCore;

namespace FanVerse.Infrastructure.Features.Organizations;

internal static class OrganizationModel
{
    public static void Configure(ModelBuilder builder)
    {
        var organizations = builder.Entity<Organization>();
        organizations.ToTable("Organizations");
        organizations.HasKey(organization => organization.Id);
        organizations.Property(organization => organization.Id).ValueGeneratedNever();

        var memberships = builder.Entity<OrganizationMembership>();
        memberships.ToTable("OrganizationMemberships");
        memberships.HasKey(membership => new { membership.OrganizationId, membership.UserId });
        memberships.HasIndex(membership => new { membership.UserId, membership.OrganizationId });
        memberships.HasOne<Organization>().WithMany().HasForeignKey(membership => membership.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
        memberships.HasOne<ApplicationUser>().WithMany().HasForeignKey(membership => membership.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        memberships.HasMany(membership => membership.Roles).WithOne()
            .HasForeignKey(grant => new { grant.OrganizationId, grant.UserId }).OnDelete(DeleteBehavior.Cascade);
        memberships.Navigation(membership => membership.Roles).HasField("roles").UsePropertyAccessMode(PropertyAccessMode.Field);

        var grants = builder.Entity<OrganizationMembershipRole>();
        grants.ToTable("OrganizationMembershipRoles", table => table.HasCheckConstraint("CK_OrganizationMembershipRoles_Role",
            $""" "Role" IN ('{nameof(OrganizationRole.OrganizerEditor)}', '{nameof(OrganizationRole.OrganizerManager)}', '{nameof(OrganizationRole.SponsorManager)}') """));
        grants.HasKey(grant => new { grant.OrganizationId, grant.UserId, grant.Role });
        grants.Property(grant => grant.Role).HasConversion<string>().HasMaxLength(32);
    }
}
