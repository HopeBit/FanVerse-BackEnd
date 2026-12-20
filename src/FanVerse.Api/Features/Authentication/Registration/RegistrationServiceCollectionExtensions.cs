using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;
using FanVerse.Api.Features.Authentication.AccountEmail;
using FanVerse.Infrastructure.Features.Authentication.Registration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using MimeKit;

namespace FanVerse.Api.Features.Authentication.Registration;

public static class RegistrationServiceCollectionExtensions
{
    internal const string RequestLinkPolicy = "registration-request-link";
    internal const string CompleteRegistrationPolicy = "registration-complete";

    public static IServiceCollection AddAccountRegistration(this IServiceCollection services,
        IConfiguration configuration, IWebHostEnvironment environment)
    {
        var recoveryEnabled = configuration.GetValue<bool>("Auth:PasswordRecovery:Enabled");
        services.AddOptions<RegistrationOptions>()
            .Bind(configuration.GetSection("Auth:Registration"))
            .Validate(options => options.RequestsPerIpPerMinute > 0,
                "Registration requests per IP per minute must be positive.")
            .Validate(options => (!options.Enabled && !recoveryEnabled) ||
                (Uri.CheckHostName(options.SmtpHost) != UriHostNameType.Unknown &&
                    options.SmtpPort is > 0 and <= 65535 &&
                    !string.IsNullOrWhiteSpace(options.SmtpUsername) &&
                    !string.IsNullOrEmpty(options.SmtpPassword) &&
                    MailboxAddress.TryParse(options.FromAddress, out _)),
                "Enabled account email flows require authenticated SMTP settings and a sender address.")
            .ValidateOnStart();

        var ipPermitLimit = configuration.GetValue("Auth:Registration:RequestsPerIpPerMinute",
            RegistrationOptions.DefaultRequestsPerIpPerMinute);
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            AddAccountIpPolicy(options, RequestLinkPolicy, ipPermitLimit);
            AddAccountIpPolicy(options, CompleteRegistrationPolicy, ipPermitLimit);
        });

        var protection = services.AddDataProtection();
        if ((configuration.GetValue<bool>("Auth:Registration:Enabled") && environment.IsProduction()) ||
            (recoveryEnabled && !environment.IsDevelopment()))
        {
            var keysPath = configuration["Auth:DataProtection:KeysPath"];
            var certificatePath = configuration["Auth:DataProtection:CertificatePath"];
            if (string.IsNullOrWhiteSpace(keysPath) || !Path.IsPathFullyQualified(keysPath) ||
                string.IsNullOrWhiteSpace(certificatePath) || !Path.IsPathFullyQualified(certificatePath))
            {
                throw new InvalidOperationException(
                    "Account email flows require absolute Data Protection key directory and certificate paths in this environment.");
            }

            var certificate = X509CertificateLoader.LoadPkcs12FromFile(certificatePath,
                configuration["Auth:DataProtection:CertificatePassword"], X509KeyStorageFlags.EphemeralKeySet);
            if (!certificate.HasPrivateKey)
            {
                certificate.Dispose();
                throw new InvalidOperationException("The Data Protection certificate must have a private key.");
            }

            protection.SetApplicationName("FanVerse")
                .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
                .ProtectKeysWithCertificate(certificate);
        }

        services.AddScoped<IAccountEmailSender, SmtpAccountEmailSender>();
        services.AddScoped<IRegistrationEmailSender, RegistrationEmailSender>();
        services.AddSingleton<AccountEmailRateLimiter>();
        services.AddScoped<IdentityAccountCreator>();
        services.AddScoped<AccountRegistration>();
        return services;
    }

    internal static void AddAccountIpPolicy(RateLimiterOptions options, string policy, int permitLimit)
    {
        options.AddPolicy(policy, context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = TimeSpan.FromMinutes(1)
                }));
    }
}
