using System.Security.Cryptography.X509Certificates;
using FanVerse.Api.Features.Authentication.Browser.OpenIddict;
using FanVerse.Api.Features.Authentication.Mobile.SignIn;
using FanVerse.Api.Features.Authentication.OpenIddict.Sessions;
using FanVerse.Infrastructure.Features.Authentication.AccountSessions;
using FanVerse.Infrastructure.Features.Authentication.OpenIddict.Sessions;
using FanVerse.Infrastructure.Persistence;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using OpenIddict.Server.AspNetCore;
using OpenIddict.Validation;
using static OpenIddict.Server.OpenIddictServerEvents;
using static OpenIddict.Server.OpenIddictServerHandlerFilters;

namespace FanVerse.Api.Features.Authentication.OpenIddict;

public static class OpenIddictServiceCollectionExtensions
{
    public static IServiceCollection AddOpenIddictServices(
        this IServiceCollection services,
        IConfiguration configuration,
        IWebHostEnvironment environment)
    {
        var auth = configuration.GetSection("Auth");

        // OpenIddict 7.9.0 logs token requests (including PKCE verifiers) at Information.
        services.AddLogging(logging => logging.AddFilter("OpenIddict", LogLevel.Warning));
        services.AddScoped<RefreshTokenStore>();
        services.AddScoped<AccountSessionStore>();

        services
            .AddOpenIddict()
            .AddCore(options =>
            {
                // Revocation must be visible to token validation on every API replica.
                options.DisableEntityCaching();
                options.UseEntityFrameworkCore()
                    .UseDbContext<ApplicationDbContext>();
            })
            .AddServer(options =>
            {
                options.SetAuthorizationEndpointUris("connect/authorize")
                    .SetEndSessionEndpointUris("connect/logout")
                    .SetTokenEndpointUris("connect/token")
                    .SetRevocationEndpointUris("connect/revoke")
                    .AllowAuthorizationCodeFlow()
                    .AllowRefreshTokenFlow()
                    .RequireProofKeyForCodeExchange()
                    .SetAccessTokenLifetime(TimeSpan.FromMinutes(15))
                    .SetRefreshTokenLifetime(TimeSpan.FromDays(14))
                    .DisableSlidingRefreshTokenExpiration()
                    .SetRefreshTokenReuseLeeway(null);

                options.AddEventHandler<HandleTokenRequestContext>(handler => handler
                    .UseScopedHandler<ValidateGrantAccount>()
                    .SetOrder(OpenIddictServerHandlers.Exchange.AttachPrincipal.Descriptor.Order + 1_000));

                options.AddEventHandler<ExtractTokenRequestContext>(handler => handler
                    .UseSingletonHandler<BoundTokenRequest>()
                    .SetOrder(OpenIddictServerAspNetCoreHandlers.ExtractPostRequest<ExtractTokenRequestContext>.Descriptor.Order - 500));

                if (configuration.GetValue<bool>(MobileLoginGrant.EnableSetting))
                {
                    options.AllowCustomFlow(MobileLoginGrant.GrantType);
                    options.AddEventHandler<HandleTokenRequestContext>(handler => handler
                        .UseScopedHandler<MobileLoginGrant>()
                        .SetOrder(OpenIddictServerHandlers.Exchange.AttachPrincipal.Descriptor.Order + 2_000));
                }

                options.RemoveEventHandler(OpenIddictServerHandlers.AttachAuthorization.Descriptor);
                options.Services.AddScoped<OpenIddictServerHandlers.AttachAuthorization>();
                options.AddEventHandler<ProcessSignInContext>(handler => handler
                    .AddFilter<RequireDegradedModeDisabled>()
                    .AddFilter<RequireAuthorizationStorageEnabled>()
                    .UseScopedHandler<AttachAccountAuthorization>()
                    .SetOrder(OpenIddictServerHandlers.AttachAuthorization.Descriptor.Order));

                options.AddEventHandler<ValidateTokenContext>(handler => handler
                    .AddFilter<RequireDegradedModeDisabled>()
                    .AddFilter<RequireTokenStorageEnabled>()
                    .UseScopedHandler<RefreshTokenRedemption>()
                    .SetOrder(OpenIddictServerHandlers.Protection.ValidateTokenEntry.Descriptor.Order - 500));

                options.RemoveEventHandler(OpenIddictServerHandlers.Protection.ValidateTokenEntry.Descriptor);
                options.Services.AddScoped<OpenIddictServerHandlers.Protection.ValidateTokenEntry>();
                options.AddEventHandler<ValidateTokenContext>(handler => handler
                    .AddFilter<RequireDegradedModeDisabled>()
                    .AddFilter<RequireTokenStorageEnabled>()
                    .AddFilter<RequireTokenIdResolved>()
                    .UseScopedHandler<SessionRevocation>()
                    .SetOrder(OpenIddictServerHandlers.Protection.ValidateTokenEntry.Descriptor.Order));

                options.RemoveEventHandler(OpenIddictServerHandlers.Revocation.RevokeToken.Descriptor);
                options.AddEventHandler<HandleRevocationRequestContext>(handler => handler
                    .AddFilter<RequireDegradedModeDisabled>()
                    .UseScopedHandler<SessionRevocation>()
                    .SetOrder(OpenIddictServerHandlers.Revocation.RevokeToken.Descriptor.Order));

                options.RemoveEventHandler(OpenIddictServerHandlers.RedeemTokenEntry.Descriptor);
                options.Services.AddScoped<OpenIddictServerHandlers.RedeemTokenEntry>();
                options.AddEventHandler<ProcessSignInContext>(handler => handler
                    .AddFilter<RequireDegradedModeDisabled>()
                    .AddFilter<RequireTokenStorageEnabled>()
                    .UseScopedHandler<RefreshTokenRedemption>()
                    .SetOrder(OpenIddictServerHandlers.RedeemTokenEntry.Descriptor.Order));

                options.Configure(server =>
                {
                    if (!Uri.TryCreate(auth["Issuer"], UriKind.Absolute, out var issuer)
                        || issuer.Scheme != Uri.UriSchemeHttps)
                    {
                        throw new InvalidOperationException("Auth:Issuer must be an absolute HTTPS URL.");
                    }

                    server.Issuer = issuer;
                    server.CodeChallengeMethods.Remove(OpenIddictConstants.CodeChallengeMethods.Plain);
                });

                options.UseAspNetCore()
                    .EnableAuthorizationEndpointPassthrough()
                    .EnableEndSessionEndpointPassthrough();

                if (environment.IsDevelopment())
                {
                    options.AddDevelopmentSigningCertificate()
                        .AddDevelopmentEncryptionCertificate();
                }
                else if (auth["Certificates:Signing:Path"] is { Length: > 0 } signingPath
                    && auth["Certificates:Encryption:Path"] is { Length: > 0 } encryptionPath)
                {
                    options.AddSigningCertificate(X509CertificateLoader.LoadPkcs12FromFile(
                        signingPath, auth["Certificates:Signing:Password"], X509KeyStorageFlags.EphemeralKeySet));

                    options.AddEncryptionCertificate(X509CertificateLoader.LoadPkcs12FromFile(
                        encryptionPath, auth["Certificates:Encryption:Password"], X509KeyStorageFlags.EphemeralKeySet));
                }
            })
            .AddValidation(options =>
            {
                options.UseLocalServer();
                options.AddAudiences("fanverse-api");
                options.EnableAuthorizationEntryValidation();
                options.AddEventHandler<OpenIddictValidationEvents.ValidateTokenContext>(handler => handler
                    .UseScopedHandler<ValidateMobileAccess>()
                    .SetOrder(OpenIddictValidationHandlers.Protection.ValidateAuthorizationEntry.Descriptor.Order + 500));
                options.UseAspNetCore();
            });

        return services;
    }
}
