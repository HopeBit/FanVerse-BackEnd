using System.Security.Cryptography;
using System.Text;

namespace FanVerse.Application.Features.Authentication.Mobile.Sessions;

public sealed record MobileSessionCredentials(
    string AccessToken, string RefreshToken, string TokenType, int AccessExpiresIn, DateTimeOffset RefreshExpiresAt);

public enum MobileCredentialKind
{
    Access,
    Refresh
}

public static class MobileCredential
{
    public const string AccessPrefix = "fvma1_";
    public const string RefreshPrefix = "fvmr1_";
    public static readonly TimeSpan AccessLifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(14);

    public static string Generate(MobileCredentialKind kind) =>
        Prefix(kind) + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[]? Digest(string? token, MobileCredentialKind kind)
    {
        var prefix = Prefix(kind);
        if (token is null || token.Length != prefix.Length + 43 ||
            !token.StartsWith(prefix, StringComparison.Ordinal) ||
            !"AEIMQUYcgkosw048".Contains(token[^1]))
        {
            return null;
        }

        foreach (var character in token.AsSpan(prefix.Length))
        {
            if (character is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_'))
            {
                return null;
            }
        }

        return SHA256.HashData(Encoding.ASCII.GetBytes(token));
    }

    private static string Prefix(MobileCredentialKind kind) =>
        kind == MobileCredentialKind.Access ? AccessPrefix : RefreshPrefix;
}
