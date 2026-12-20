using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using FanVerse.Api.Features.Authentication.Mobile;
using FanVerse.Api.Features.Authentication.OpenIddict;
using FanVerse.Api.Features.Profiles;
using FanVerse.Api.Versioning;
using FanVerse.Application.Features.Profiles;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Features.Profiles;
using FanVerse.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace FanVerse.IntegrationTests.Fixtures;

internal static class HttpsTestApp
{
    public const string TestConnectionVariable = "FANVERSE_AUTH_TEST_CONNECTION";
    public const string TestIssuer = "https://localhost/";

    public static WebApplicationBuilder CreateBuilder(X509Certificate2 certificate, string databasePrefix,
        IInterceptor? interceptor = null, Action<IConfiguration>? configure = null)
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable(TestConnectionVariable)!)
        {
            Database = $"{databasePrefix}_{Guid.NewGuid():N}",
            IncludeErrorDetail = false,
            // A new database per host would leave an independent Npgsql pool for every test.
            Pooling = false
        };
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(MeController).Assembly.GetName().Name,
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = "IntegrationTest"
        });
        builder.Configuration["Auth:Issuer"] = TestIssuer;
        configure?.Invoke(builder.Configuration);
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server =>
            server.Listen(IPAddress.Loopback, 0, endpoint => endpoint.UseHttps(certificate)));
        builder.Services.AddDbContext<ApplicationDbContext>(options =>
        {
            options.UseNpgsql(connection.ConnectionString);
            if (interceptor is not null)
            {
                options.AddInterceptors(interceptor);
            }
        });
        builder.Services.AddControllersWithViews();
        builder.Services.AddFanVerseApiVersioning();
        builder.Services.AddScoped<IUserProfileStore, EfUserProfileStore>();
        builder.Services.AddIdentityCore<ApplicationUser>(options => options.User.RequireUniqueEmail = true)
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders()
            .AddSignInManager();
        builder.Services.AddAuthentication().AddIdentityCookies();
        builder.Services.AddOpenIddictServices(builder.Configuration, builder.Environment);
        builder.Services.AddMobileAuthentication(builder.Configuration);
        builder.Services.AddOpenIddict().AddServer(options =>
            options.AddSigningCertificate(certificate).AddEncryptionCertificate(certificate));
        return builder;
    }

    public static string GetAddress(WebApplication app) => app.Services.GetRequiredService<IServer>()
        .Features.Get<IServerAddressesFeature>()!.Addresses.Single();

    public static HttpClient CreateClient(string address, X509Certificate2 certificate, bool useCookies) =>
        new(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = useCookies,
            UseProxy = false,
            ServerCertificateCustomValidationCallback = (_, presented, _, _) => presented?.Thumbprint == certificate.Thumbprint
        })
        {
            BaseAddress = new Uri(address)
        };

    public static async Task<Dictionary<string, string>> ReadHiddenFieldsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        return Regex.Matches(html, """<input\b(?=[^>]*\btype="hidden")(?=[^>]*\bname="(?<name>[^"]+)")(?=[^>]*\bvalue="(?<value>[^"]*)")[^>]*>""")
            .ToDictionary(match => WebUtility.HtmlDecode(match.Groups["name"].Value),
                match => WebUtility.HtmlDecode(match.Groups["value"].Value));
    }

    public static X509Certificate2 CreateCertificate(X509KeyStorageFlags storageFlags = X509KeyStorageFlags.UserKeySet)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), null, storageFlags);
    }
}
