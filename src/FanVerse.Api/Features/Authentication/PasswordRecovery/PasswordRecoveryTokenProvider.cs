using FanVerse.Infrastructure.Features.Authentication.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FanVerse.Api.Features.Authentication.PasswordRecovery;

public sealed class PasswordRecoveryTokenOptions : DataProtectionTokenProviderOptions
{
    internal const string ProviderName = "FanVerse.PasswordRecovery.v1";
    public const int LifetimeMinutes = 30;

    public PasswordRecoveryTokenOptions()
    {
        Name = ProviderName;
        TokenLifespan = TimeSpan.FromMinutes(LifetimeMinutes);
    }
}

internal sealed class PasswordRecoveryTokenProvider(
    IDataProtectionProvider protection,
    IOptions<PasswordRecoveryTokenOptions> options,
    ILogger<DataProtectorTokenProvider<ApplicationUser>> logger)
    : DataProtectorTokenProvider<ApplicationUser>(protection, options, logger);
