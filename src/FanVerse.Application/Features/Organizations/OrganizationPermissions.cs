using FanVerse.Domain.Features.Organizations;

namespace FanVerse.Application.Features.Organizations;

public enum OrganizationPermission
{
    EditEventDraft = 1,
    PublishEvent,
    ReviewVolunteerApplication,
    ReadOrganizerMetrics,
    ReadCampaignMetrics
}

public static class OrganizationPermissions
{
    public static OrganizationRole? RequiredRole(OrganizationPermission permission) => permission switch
    {
        OrganizationPermission.EditEventDraft => OrganizationRole.OrganizerEditor,
        OrganizationPermission.PublishEvent or
            OrganizationPermission.ReviewVolunteerApplication or
            OrganizationPermission.ReadOrganizerMetrics => OrganizationRole.OrganizerManager,
        OrganizationPermission.ReadCampaignMetrics => OrganizationRole.SponsorManager,
        _ => null
    };
}
