using FanVerse.Api.Features.Authentication.Registration;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using Microsoft.AspNetCore.Identity;

namespace FanVerse.Api.Features.Authentication.PasswordRecovery;

public static class PasswordRecoveryServiceCollectionExtensions
{
    internal const string EnabledSetting = "Auth:PasswordRecovery:Enabled";
    internal const string RequestPolicy = "password-recovery-request";
    internal const string ResetPolicy = "password-recovery-complete";

    public static IServiceCollection AddPasswordRecovery(this IServiceCollection services, IConfiguration configuration)
    {
        var permitLimit = configuration.GetValue("Auth:PasswordRecovery:RequestsPerIpPerMinute", 120);
        if (permitLimit <= 0)
        {
            throw new InvalidOperationException("Password recovery requests per IP per minute must be positive.");
        }

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            RegistrationServiceCollectionExtensions.AddAccountIpPolicy(options, RequestPolicy, permitLimit);
            RegistrationServiceCollectionExtensions.AddAccountIpPolicy(options, ResetPolicy, permitLimit);
        });

        new IdentityBuilder(typeof(ApplicationUser), services)
            .AddTokenProvider<PasswordRecoveryTokenProvider>(PasswordRecoveryTokenOptions.ProviderName);
        services.Configure<IdentityOptions>(options =>
            options.Tokens.PasswordResetTokenProvider = PasswordRecoveryTokenOptions.ProviderName);

        services.AddSingleton<PasswordRecoveryEmails>();
        if (configuration.GetValue<bool>(EnabledSetting))
        {
            services.AddHostedService(provider => provider.GetRequiredService<PasswordRecoveryEmails>());
        }

        services.AddScoped<PasswordRecovery>();
        return services;
    }
}
