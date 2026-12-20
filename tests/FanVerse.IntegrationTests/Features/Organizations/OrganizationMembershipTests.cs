using FanVerse.Domain.Features.Organizations;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Features.Organizations;
using FanVerse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static FanVerse.IntegrationTests.Fixtures.HttpsTestApp;

namespace FanVerse.IntegrationTests.Features.Organizations;

public sealed class OrganizationMembershipTests
{
    [Fact]
    public void GrantRole_RejectsUnknownRolesAndGrantsToRevokedMemberships()
    {
        var membership = new OrganizationMembership(Guid.NewGuid(), Guid.NewGuid());
        Assert.Throws<ArgumentOutOfRangeException>(() => membership.GrantRole((OrganizationRole)0));

        membership.GrantRole(OrganizationRole.OrganizerEditor);
        membership.GrantRole(OrganizationRole.OrganizerEditor);
        var grant = Assert.Single(membership.Roles);
        Assert.Null(grant.RevokedAt);

        var revokedAt = new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.FromHours(2));
        membership.Revoke(revokedAt);
        membership.Revoke(revokedAt.AddMinutes(1));
        Assert.Equal(revokedAt.ToUniversalTime(), membership.RevokedAt);
        Assert.Equal(revokedAt.ToUniversalTime(), grant.RevokedAt);
        Assert.Throws<InvalidOperationException>(() => membership.GrantRole(OrganizationRole.OrganizerManager));
    }

    [PostgresFact]
    public async Task Memberships_ScopeRolesToTheirOrganizationAndRequireExplicitRegrant()
    {
        var options = await CreateDatabaseAsync();
        await using var db = new ApplicationDbContext(options);
        var (first, second, user) = await SeedMembershipsAsync(db);
        var memberships = new OrganizationMembershipStore(db);

        Assert.True(await memberships.HasActiveRoleAsync(first, user, OrganizationRole.OrganizerEditor, default));
        Assert.False(await memberships.HasActiveRoleAsync(first, user, OrganizationRole.OrganizerManager, default));
        Assert.False(await memberships.HasActiveRoleAsync(second, user, OrganizationRole.OrganizerEditor, default));
        Assert.True(await memberships.HasActiveRoleAsync(second, user, OrganizationRole.OrganizerManager, default));
        Assert.False(await memberships.HasActiveRoleAsync(first, Guid.NewGuid(), OrganizationRole.OrganizerEditor, default));

        var firstMembership = await db.Set<OrganizationMembership>().Include(membership => membership.Roles)
            .SingleAsync(membership => membership.OrganizationId == first && membership.UserId == user);
        firstMembership.GrantRole(OrganizationRole.OrganizerManager);
        firstMembership.RevokeRole(OrganizationRole.OrganizerEditor, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();
        Assert.False(await memberships.HasActiveRoleAsync(first, user, OrganizationRole.OrganizerEditor, default));
        Assert.True(await memberships.HasActiveRoleAsync(first, user, OrganizationRole.OrganizerManager, default));

        firstMembership.Revoke(DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();
        Assert.False(await memberships.HasActiveRoleAsync(first, user, OrganizationRole.OrganizerManager, default));
        firstMembership.Reactivate();
        await db.SaveChangesAsync();
        Assert.False(await memberships.HasActiveRoleAsync(first, user, OrganizationRole.OrganizerManager, default));
        Assert.False(await memberships.HasActiveRoleAsync(first, user, OrganizationRole.OrganizerEditor, default));

        firstMembership.GrantRole(OrganizationRole.OrganizerEditor);
        await db.SaveChangesAsync();
        Assert.True(await memberships.HasActiveRoleAsync(first, user, OrganizationRole.OrganizerEditor, default));
        Assert.False(await memberships.HasActiveRoleAsync(first, user, OrganizationRole.OrganizerManager, default));
        Assert.True(await memberships.HasActiveRoleAsync(second, user, OrganizationRole.OrganizerManager, default));
    }

    [PostgresFact]
    public async Task Revocation_IsVisibleAfterCommitAndDoesNotChangeAnotherOrganization()
    {
        var options = await CreateDatabaseAsync();
        await using var writer = new ApplicationDbContext(options);
        var (first, second, user) = await SeedMembershipsAsync(writer);
        await using var reader = new ApplicationDbContext(options);
        var memberships = new OrganizationMembershipStore(reader);

        await using var transaction = await writer.Database.BeginTransactionAsync();
        var membership = await writer.Set<OrganizationMembership>().Include(item => item.Roles)
            .SingleAsync(item => item.OrganizationId == first && item.UserId == user);
        membership.RevokeRole(OrganizationRole.OrganizerEditor, DateTimeOffset.UtcNow);
        await writer.SaveChangesAsync();

        Assert.True(await memberships.HasActiveRoleAsync(first, user, OrganizationRole.OrganizerEditor, default));
        await transaction.CommitAsync();
        Assert.False(await memberships.HasActiveRoleAsync(first, user, OrganizationRole.OrganizerEditor, default));
        Assert.True(await memberships.HasActiveRoleAsync(second, user, OrganizationRole.OrganizerManager, default));
    }

    [PostgresFact]
    public async Task DeletingAnOrganization_RemovesItsGrantsAndKeepsTheAccountAndOtherMemberships()
    {
        var options = await CreateDatabaseAsync();
        await using var db = new ApplicationDbContext(options);
        var (first, second, user) = await SeedMembershipsAsync(db);

        Assert.Equal(1, await db.Set<Organization>().Where(organization => organization.Id == first).ExecuteDeleteAsync());

        Assert.True(await db.Users.AnyAsync(account => account.Id == user));
        Assert.False(await db.Set<OrganizationMembership>().AnyAsync(membership => membership.OrganizationId == first));
        Assert.False(await db.Set<OrganizationMembershipRole>().AnyAsync(grant => grant.OrganizationId == first));
        var memberships = new OrganizationMembershipStore(db);
        Assert.True(await memberships.HasActiveRoleAsync(second, user, OrganizationRole.OrganizerManager, default));
    }

    [PostgresFact]
    public async Task DatabaseConstraints_RejectDuplicateOrUnrelatedMembershipsAndPlatformRoles()
    {
        var options = await CreateDatabaseAsync();
        await using var db = new ApplicationDbContext(options);
        var (first, second, user) = await SeedMembershipsAsync(db);
        var anotherUser = Guid.NewGuid();
        db.Users.Add(new ApplicationUser { Id = anotherUser });
        db.Add(new OrganizationMembership(second, anotherUser));
        await db.SaveChangesAsync();

        await AssertSqlStateAsync(PostgresErrorCodes.UniqueViolation, () => InsertMembershipAsync(first, user));
        await AssertSqlStateAsync(PostgresErrorCodes.ForeignKeyViolation, () => InsertMembershipAsync(Guid.NewGuid(), user));
        await AssertSqlStateAsync(PostgresErrorCodes.ForeignKeyViolation, () => InsertMembershipAsync(first, Guid.NewGuid()));
        await AssertSqlStateAsync(PostgresErrorCodes.UniqueViolation,
            () => InsertRoleAsync(first, user, nameof(OrganizationRole.OrganizerEditor)));
        await AssertSqlStateAsync(PostgresErrorCodes.ForeignKeyViolation,
            () => InsertRoleAsync(first, anotherUser, nameof(OrganizationRole.OrganizerEditor)));
        await AssertSqlStateAsync(PostgresErrorCodes.CheckViolation,
            () => InsertRoleAsync(first, user, "PlatformAdmin"));

        Task<int> InsertMembershipAsync(Guid organizationId, Guid userId) => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "OrganizationMemberships" ("OrganizationId", "UserId")
            VALUES ({organizationId}, {userId})
            """);

        Task<int> InsertRoleAsync(Guid organizationId, Guid userId, string role) => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "OrganizationMembershipRoles" ("OrganizationId", "UserId", "Role")
            VALUES ({organizationId}, {userId}, {role})
            """);
    }

    private static async Task AssertSqlStateAsync(string expected, Func<Task<int>> execute)
    {
        var exception = await Assert.ThrowsAsync<PostgresException>(execute);
        Assert.Equal(expected, exception.SqlState);
    }

    private static async Task<(Guid First, Guid Second, Guid User)> SeedMembershipsAsync(ApplicationDbContext db)
    {
        var first = new Organization(Guid.NewGuid());
        var second = new Organization(Guid.NewGuid());
        var user = new ApplicationUser { Id = Guid.NewGuid() };
        var firstMembership = new OrganizationMembership(first.Id, user.Id);
        firstMembership.GrantRole(OrganizationRole.OrganizerEditor);
        var secondMembership = new OrganizationMembership(second.Id, user.Id);
        secondMembership.GrantRole(OrganizationRole.OrganizerManager);
        db.AddRange(first, second, user, firstMembership, secondMembership);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return (first.Id, second.Id, user.Id);
    }

    private static async Task<DbContextOptions<ApplicationDbContext>> CreateDatabaseAsync()
    {
        // Use a unique database per test. The disposable PostgreSQL service owns database cleanup.
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable(TestConnectionVariable)!)
        {
            Database = $"fanverse_memberships_{Guid.NewGuid():N}",
            IncludeErrorDetail = false,
            Pooling = false
        };
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection.ConnectionString).Options;
        await using var db = new ApplicationDbContext(options);
        Assert.True(await db.Database.EnsureCreatedAsync());
        return options;
    }

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TestConnectionVariable)))
            {
                Skip = $"Set {TestConnectionVariable} to an isolated PostgreSQL test server.";
            }
        }
    }
}
