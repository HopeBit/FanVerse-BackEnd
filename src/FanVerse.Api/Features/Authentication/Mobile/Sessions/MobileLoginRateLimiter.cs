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
    private readonly PartitionedRateLimiter<string> addresses;

    public MobileLoginRateLimiter(IOptions<MobileAuthOptions> options)
    {
        global = new FixedWindowRateLimiter(Window(options.Value.LoginAttemptsTotal));
        accounts = PartitionedRateLimiter.Create<string, string>(key =>
            RateLimitPartition.GetFixedWindowLimiter(key, _ => Window(options.Value.LoginAttemptsPerAccount)));
        addresses = PartitionedRateLimiter.Create<string, string>(address =>
            RateLimitPartition.GetFixedWindowLimiter(address, _ => Window(options.Value.LoginAttemptsPerIp)));
    }

    public bool TryAcquire(string normalizedAccountKey, out TimeSpan retryAfter) =>
        TryAcquire(normalizedAccountKey, null, out retryAfter);

    public bool TryAcquire(string normalizedAccountKey, string? address, out TimeSpan retryAfter)
    {
        using var globalLease = global.AttemptAcquire();
        if (!globalLease.IsAcquired)
        {
            retryAfter = RetryAfter(globalLease);
            return false;
        }

        if (address is not null)
        {
            using var addressLease = addresses.AttemptAcquire(address);
            if (!addressLease.IsAcquired)
            {
                retryAfter = RetryAfter(addressLease);
                return false;
            }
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
        addresses.Dispose();
    }
}
