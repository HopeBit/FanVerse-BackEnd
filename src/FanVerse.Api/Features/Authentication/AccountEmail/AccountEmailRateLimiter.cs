using System.Threading.RateLimiting;

namespace FanVerse.Api.Features.Authentication.AccountEmail;

public sealed class AccountEmailRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<string> limiter = PartitionedRateLimiter.Create<string, string>(
        email => RateLimitPartition.GetFixedWindowLimiter(email, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 3,
            Window = TimeSpan.FromMinutes(10)
        }));

    public bool TryAcquire(string normalizedEmail)
    {
        using var lease = limiter.AttemptAcquire(normalizedEmail);
        return lease.IsAcquired;
    }

    public void Dispose() => limiter.Dispose();
}
