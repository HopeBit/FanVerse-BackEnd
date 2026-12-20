using System.Security.Cryptography;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FanVerse.Infrastructure.Features.Authentication.Mobile.Sessions;

public sealed class MobilePasswordWork(IOptions<PasswordHasherOptions> options)
{
    private readonly ApplicationUser placeholder = new();
    private readonly PasswordHasher<ApplicationUser> hasher = new(options);
    private string? hash;
    private readonly object gate = new();

    public void Check(string password)
    {
        string comparison;
        lock (gate)
        {
            comparison = hash ??= hasher.HashPassword(placeholder, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        }

        hasher.VerifyHashedPassword(placeholder, comparison, password);
    }
}
