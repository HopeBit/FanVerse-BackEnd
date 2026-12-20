using FanVerse.Api.Features.Authentication.Mobile.Sessions;
using FanVerse.Api.Features.Authentication.Registration;
using FanVerse.Application.Features.Authentication.Mobile.Sessions;
using FanVerse.Infrastructure.Features.Authentication.Mobile.Sessions;
using Microsoft.AspNetCore.Authentication;
using OpenIddict.Validation.AspNetCore;

namespace FanVerse.Api.Features.Authentication.Mobile;

public static class MobileAuthServiceCollectionExtensions
{
    public const string LoginIpPolicy = "mobile-login-ip";
    public const string RefreshIpPolicy = "mobile-refresh-ip";
    public const string RevokeIpPolicy = "mobile-revoke-ip";

    public static IServiceCollection AddMobileAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("Auth:Mobile");
        services.AddOptions<MobileAuthOptions>().Bind(section)
            .Validate(options => options.LoginAttemptsPerIp > 0 && options.LoginAttemptsPerAccount > 0 &&
                options.LoginAttemptsTotal > 0, "Mobile login limits must be positive.")
            .Validate(options => !options.IssuanceEnabled || options.ValidationEnabled,
                "Mobile issuance requires mobile access validation.")
            .ValidateOnStart();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<MobilePasswordWork>();
        services.AddScoped<MobileAccountCredentials>();
        services.AddSingleton<MobileLoginRateLimiter>();
        services.AddScoped<MobileSessionStore>();
        services.AddScoped<IMobileSessionStore>(provider => provider.GetRequiredService<MobileSessionStore>());
        services.AddHostedService<MobileSessionCleanup>();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            RegistrationServiceCollectionExtensions.AddAccountIpPolicy(options, LoginIpPolicy,
                section.GetValue(nameof(MobileAuthOptions.LoginAttemptsPerIp), 120));
            RegistrationServiceCollectionExtensions.AddAccountIpPolicy(options, RefreshIpPolicy, 600);
            RegistrationServiceCollectionExtensions.AddAccountIpPolicy(options, RevokeIpPolicy, 600);
        });

        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, MobileSessionAuthentication>(MobileSessionAuthentication.SchemeName, _ => { })
            .AddPolicyScheme(MobileSessionAuthentication.ProfileScheme, null, options =>
            {
                options.ForwardDefaultSelector = context =>
                {
                    var bearer = MobileSessionAuthentication.ReadBearer(context.Request);
                    return bearer is null || bearer.StartsWith(MobileCredential.AccessPrefix, StringComparison.Ordinal) ||
                        bearer.StartsWith(MobileCredential.RefreshPrefix, StringComparison.Ordinal)
                        ? MobileSessionAuthentication.SchemeName
                        : OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
                };
            });
        services.AddAuthorizationBuilder().AddPolicy(MobileSessionAuthentication.ProfilePolicy, policy =>
            policy.AddAuthenticationSchemes(MobileSessionAuthentication.ProfileScheme).RequireAuthenticatedUser());
        return services;
    }
}
