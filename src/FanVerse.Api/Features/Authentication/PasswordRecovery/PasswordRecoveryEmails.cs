using System.Text;
using System.Threading.Channels;
using FanVerse.Api.Features.Authentication.AccountEmail;
using FanVerse.Api.Features.Authentication.Mobile.Accounts;
using FanVerse.Infrastructure.Features.Authentication.AccountSessions;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using OpenIddict.Server;

namespace FanVerse.Api.Features.Authentication.PasswordRecovery;

public sealed class PasswordRecoveryEmails(
    IServiceScopeFactory scopes,
    IOptionsMonitor<OpenIddictServerOptions> serverOptions,
    ILogger<PasswordRecoveryEmails> logger) : BackgroundService
{
    private readonly Channel<(string Address, bool PasswordChanged, bool UseMobileLink)> queue =
        Channel.CreateBounded<(string, bool, bool)>(new BoundedChannelOptions(128) { SingleReader = true });

    public bool TryEnqueue(string address, bool passwordChanged, bool useMobileLink = false) =>
        queue.Writer.TryWrite((address, passwordChanged, useMobileLink));

    public void NotifyPasswordChanged(string address)
    {
        if (!TryEnqueue(address, passwordChanged: true))
        {
            logger.LogWarning("A password change notification could not be queued.");
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var limits = new AccountEmailRateLimiter();
        await foreach (var (address, passwordChanged, useMobileLink) in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var sender = scope.ServiceProvider.GetRequiredService<IAccountEmailSender>();
                if (passwordChanged)
                {
                    await sender.SendAsync(address, "Your FanVerse password changed",
                        "Your FanVerse password has been reset. If you did not request the change, contact FanVerse support.",
                        stoppingToken);
                    continue;
                }

                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                if (!limits.TryAcquire(users.NormalizeEmail(address)!))
                {
                    continue;
                }

                var user = await users.FindByEmailAsync(address);
                if (user is null || !AccountSessionStore.CanRecover(user))
                {
                    continue;
                }

                var token = await users.GeneratePasswordResetTokenAsync(user);
                var endpoint = new Uri(serverOptions.CurrentValue.Issuer!,
                    useMobileLink ? MobileAccountLinks.Recovery : "/account/reset-password");
                var link = QueryHelpers.AddQueryString(endpoint.AbsoluteUri, new Dictionary<string, string?>
                {
                    ["userId"] = user.Id.ToString(),
                    ["proof"] = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token))
                });
                await sender.SendAsync(user.Email!, "Reset your FanVerse password",
                    $"Open this link within {PasswordRecoveryTokenOptions.LifetimeMinutes} minutes to reset your password:\n\n{link}" +
                    "\n\nIf you did not request this, you can ignore this email.", stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Account recovery email processing failed. Failure type: {FailureType}.",
                    exception.GetType().Name);
            }
        }
    }
}
