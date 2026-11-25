using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;
using FanVerse.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using MimeKit;

namespace FanVerse.Api.Authentication;

public static class RegistrationServiceCollectionExtensions
{
    internal const string RequestLinkPolicy = "registration-request-link";
    internal const string CompleteRegistrationPolicy = "registration-complete";

    public static IServiceCollection AddAccountRegistration(this IServiceCollection services,
        IConfiguration configuration, IWebHostEnvironment environment)
    {
        services.AddOptions<RegistrationOptions>()
            .Bind(configuration.GetSection("Auth:Registration"))
            .Validate(options => options.RequestsPerIpPerMinute > 0,
                "Registration requests per IP per minute must be positive.")
            .Validate(options => !options.Enabled ||
                (Uri.CheckHostName(options.SmtpHost) != UriHostNameType.Unknown &&
                    options.SmtpPort is > 0 and <= 65535 &&
                    !string.IsNullOrWhiteSpace(options.SmtpUsername) &&
                    !string.IsNullOrEmpty(options.SmtpPassword) &&
                    MailboxAddress.TryParse(options.FromAddress, out _)),
                "Enabled account registration requires authenticated SMTP settings and a sender address.")
            .ValidateOnStart();

        var ipPermitLimit = configuration.GetValue("Auth:Registration:RequestsPerIpPerMinute",
            RegistrationOptions.DefaultRequestsPerIpPerMinute);
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            AddRegistrationIpPolicy(options, RequestLinkPolicy, ipPermitLimit);
            AddRegistrationIpPolicy(options, CompleteRegistrationPolicy, ipPermitLimit);
        });

        var protection = services.AddDataProtection();
        if (configuration.GetValue<bool>("Auth:Registration:Enabled") && environment.IsProduction())
        {
            var keysPath = configuration["Auth:DataProtection:KeysPath"];
            var certificatePath = configuration["Auth:DataProtection:CertificatePath"];
            if (string.IsNullOrWhiteSpace(keysPath) || !Path.IsPathFullyQualified(keysPath) ||
                string.IsNullOrWhiteSpace(certificatePath) || !Path.IsPathFullyQualified(certificatePath))
            {
                throw new InvalidOperationException(
                    "Production registration requires absolute Data Protection key directory and certificate paths.");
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

        services.AddScoped<IRegistrationEmailSender, SmtpRegistrationEmailSender>();
        services.AddSingleton<RegistrationEmailRateLimiter>();
        services.AddScoped<IdentityAccountCreator>();
        services.AddScoped<AccountRegistration>();
        return services;
    }

    private static void AddRegistrationIpPolicy(RateLimiterOptions options, string policy, int permitLimit)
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
