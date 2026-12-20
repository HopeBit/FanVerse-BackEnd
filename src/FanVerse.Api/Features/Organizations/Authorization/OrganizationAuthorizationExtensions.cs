using Microsoft.AspNetCore.Authorization;
using OpenIddict.Validation.AspNetCore;

namespace FanVerse.Api.Features.Organizations.Authorization;

public static class OrganizationAuthorizationExtensions
{
    public const string StaffWebPolicy = "OrganizationStaffWebBearer";

    public static IServiceCollection AddOrganizationAuthorization(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<IAuthorizationHandler, OrganizationPermissionHandler>();
        services.AddAuthorizationBuilder().AddPolicy(StaffWebPolicy, policy => policy
            .AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser());
        return services;
    }
}
