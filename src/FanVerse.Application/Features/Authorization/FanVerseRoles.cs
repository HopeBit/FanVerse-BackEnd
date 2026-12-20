using FanVerse.Domain.Features.Organizations;

namespace FanVerse.Application.Features.Authorization;

public static class FanVerseRoles
{
    public const string Fan = "Fan";
    public const string Volunteer = "Volunteer";
    public const string OrganizerEditor = nameof(OrganizationRole.OrganizerEditor);
    public const string OrganizerManager = nameof(OrganizationRole.OrganizerManager);
    public const string SponsorManager = nameof(OrganizationRole.SponsorManager);
    public const string PlatformAdmin = "PlatformAdmin";
}
