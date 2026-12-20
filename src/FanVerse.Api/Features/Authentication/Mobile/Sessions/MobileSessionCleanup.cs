using FanVerse.Infrastructure.Features.Authentication.Mobile.Sessions;
using Microsoft.Extensions.Options;

namespace FanVerse.Api.Features.Authentication.Mobile.Sessions;

internal sealed class MobileSessionCleanup(
    IServiceScopeFactory scopes,
    IOptionsMonitor<MobileAuthOptions> options,
    ILogger<MobileSessionCleanup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var interval = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await interval.WaitForNextTickAsync(stoppingToken))
        {
            if (!options.CurrentValue.ValidationEnabled)
            {
                continue;
            }

            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<MobileSessionStore>().PruneExpiredAsync(stoppingToken);
            }
            catch (Exception exception) when (MobileSessionAuthentication.IsStoreFailure(exception))
            {
                logger.LogWarning("Mobile credential cleanup unavailable. Failure type: {FailureType}.", exception.GetType().Name);
            }
        }
    }
}
