using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FanVerse.IntegrationTests.Persistence;

public class IdentitySchemaTests
{
    [Fact]
    public void InitialMigrationMatchesIdentityModel()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Database=fanverse_test;Username=test;Password=test")
            .Options;

        using var db = new ApplicationDbContext(options);

        Assert.Contains("20261119195335_InitialIdentity", db.Database.GetMigrations());
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal("AspNetUsers", db.Model.FindEntityType(typeof(ApplicationUser))?.GetTableName());
        Assert.Contains("CREATE TABLE \"AspNetUsers\"", db.Database.GenerateCreateScript());
    }

    [Fact]
    public void OpenIddictModelIncludesIdentityAndTokenTables()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Database=fanverse_test");


        using var db = new ApplicationDbContext(options.Options);
        var sql = db.Database.GenerateCreateScript();


        Assert.Contains("CREATE TABLE \"AspNetUsers\"", sql);
        Assert.Contains("CREATE TABLE \"OpenIddictApplications\"", sql);
        Assert.Contains("CREATE TABLE \"OpenIddictTokens\"", sql);

    }
}
