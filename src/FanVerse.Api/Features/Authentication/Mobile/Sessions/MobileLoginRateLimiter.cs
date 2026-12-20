using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace FanVerse.Api.Features.Authentication.Mobile.Sessions;

public sealed class MobileLoginRateLimiter : IDisposable
{
    private readonly byte[] key = RandomNumberGenerator.GetBytes(32);
    private readonly FixedWindowRateLimiter global;
    private readonly PartitionedRateLimiter<string> accounts;

    public MobileLoginRateLimiter(IOptions<MobileAuthOptions> options)
    {
        global = new FixedWindowRateLimiter(Window(options.Value.LoginAttemptsTotal));
        accounts = PartitionedRateLimiter.Create<string, string>(key =>
            RateLimitPartition.GetFixedWindowLimiter(key, _ => Window(options.Value.LoginAttemptsPerAccount)));
    }

    public bool TryAcquire(string normalizedAccountKey, out TimeSpan retryAfter)
    {
        using var globalLease = global.AttemptAcquire();
        if (!globalLease.IsAcquired)
        {
            retryAfter = RetryAfter(globalLease);
            return false;
        }

        var lookup = Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(normalizedAccountKey)));
        using var accountLease = accounts.AttemptAcquire(lookup);
        retryAfter = RetryAfter(accountLease);
        return accountLease.IsAcquired;
    }

    private static FixedWindowRateLimiterOptions Window(int limit) => new()
    {
        PermitLimit = limit,
        Window = TimeSpan.FromMinutes(1),
        AutoReplenishment = true
    };

    private static TimeSpan RetryAfter(RateLimitLease lease) =>
        lease.TryGetMetadata(MetadataName.RetryAfter, out var retry) ? retry : TimeSpan.FromMinutes(1);

    public void Dispose()
    {
        global.Dispose();
        accounts.Dispose();
    }
}
