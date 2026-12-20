using System.Net.Mail;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace FanVerse.Api.Features.Authentication;

internal static class AccountAuthInput
{
    public static string? ReadEmail(string? input)
    {
        var email = input?.Trim();
        return email is { Length: > 0 and <= 256 } && MailAddress.TryCreate(email, out var parsed) &&
            string.Equals(email, parsed.Address, StringComparison.Ordinal) && !email.Any(char.IsControl) ? email : null;
    }

    public static string? DecodeRecoveryProof(string? proof)
    {
        if (proof is not { Length: > 0 and <= 4096 })
        {
            return null;
        }

        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(proof));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
