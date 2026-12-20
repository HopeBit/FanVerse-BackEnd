using System.Security.Cryptography;
using FanVerse.Api.Features.Authentication.AccountEmail;
using FanVerse.Api.Features.Authentication.Mobile.Accounts;
using FanVerse.Infrastructure.Features.Authentication.Registration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using OpenIddict.Server;

namespace FanVerse.Api.Features.Authentication.Registration;

public sealed class AccountRegistration(
    IDataProtectionProvider protection,
    IOptionsMonitor<OpenIddictServerOptions> serverOptions,
    IRegistrationEmailSender sender,
    ILookupNormalizer normalizer,
    AccountEmailRateLimiter emailRateLimiter,
    IdentityAccountCreator accountCreator)
{
    private readonly ITimeLimitedDataProtector proof = protection
        .CreateProtector("FanVerse.AccountRegistration.EmailProof.v1")
        .ToTimeLimitedDataProtector();

    public async Task SendVerificationAsync(string email, CancellationToken cancellationToken, bool useMobileLink = false)
    {
        if (!emailRateLimiter.TryAcquire(normalizer.NormalizeEmail(email)!))
        {
            return;
        }

        var token = proof.Protect(email, TimeSpan.FromMinutes(30));
        var endpoint = new Uri(serverOptions.CurrentValue.Issuer!,
            useMobileLink ? MobileAccountLinks.Registration : "/account/register/complete");
        var link = QueryHelpers.AddQueryString(endpoint.AbsoluteUri, "proof", token);
        await sender.SendAsync(email, new Uri(link), cancellationToken);
    }

    public string? ReadVerifiedAddress(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 4096)
        {
            return null;
        }

        try
        {
            return proof.Unprotect(token);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return null;
        }
    }

    public Task<IdentityResult> CreateAccountAsync(string verifiedEmail, string password) =>
        accountCreator.CreateAsync(verifiedEmail, password);
}
