using FanVerse.Application.Features.Profiles;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Features.Authentication.Mobile.Sessions;
using FanVerse.Infrastructure.Features.Organizations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace FanVerse.Infrastructure.Persistence;

public class ApplicationDbContext(
    DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        var users = builder.Entity<ApplicationUser>();
        users.HasIndex(user => user.NormalizedEmail).IsUnique();
        users.Property(user => user.DisplayName).HasMaxLength(ProfilePatch.MaxDisplayNameLength);
        users.Property(user => user.Locale).HasMaxLength(2);
        builder.UseOpenIddict();
        MobileSessionModel.Configure(builder);
        OrganizationModel.Configure(builder);
    }
}
