using System.Security.Cryptography;
using FanVerse.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using OpenIddict.Server;

namespace FanVerse.Api.Authentication;

public sealed class AccountRegistration(
    IDataProtectionProvider protection,
    IOptionsMonitor<OpenIddictServerOptions> serverOptions,
    IRegistrationEmailSender sender,
    ILookupNormalizer normalizer,
    RegistrationEmailRateLimiter emailRateLimiter,
    IdentityAccountCreator accountCreator)
{
    private readonly ITimeLimitedDataProtector proof = protection
        .CreateProtector("FanVerse.AccountRegistration.EmailProof.v1")
        .ToTimeLimitedDataProtector();

    public async Task SendVerificationAsync(string email, CancellationToken cancellationToken)
    {
        if (!emailRateLimiter.TryAcquire(normalizer.NormalizeEmail(email)!))
        {
            return;
        }

        var token = proof.Protect(email, TimeSpan.FromMinutes(30));
        var endpoint = new Uri(serverOptions.CurrentValue.Issuer!, "/account/register/complete");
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
