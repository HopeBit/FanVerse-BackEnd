using FanVerse.Infrastructure.Features.Authentication.AccountSessions;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using Microsoft.AspNetCore.Identity;

namespace FanVerse.Api.Features.Authentication.PasswordRecovery;

public sealed class PasswordRecovery(
    UserManager<ApplicationUser> users,
    IServiceScopeFactory scopes,
    PasswordRecoveryEmails emails)
{
    public bool Request(string address, bool useMobileLink = false) =>
        emails.TryEnqueue(address, passwordChanged: false, useMobileLink);

    public async Task<bool> IsValidAsync(Guid userId, string token)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        return user is not null && AccountSessionStore.CanRecover(user) &&
            await users.VerifyUserTokenAsync(user, users.Options.Tokens.PasswordResetTokenProvider,
                UserManager<ApplicationUser>.ResetPasswordTokenPurpose, token);
    }

    public async Task<IdentityResult> CompleteAsync(Guid userId, string token, string password, CancellationToken cancellationToken)
    {
        // Cookie validation or the form's proof check may already have tracked this account in the HTTP scope.
        await using var scope = scopes.CreateAsyncScope();
        var sessions = scope.ServiceProvider.GetRequiredService<AccountSessionStore>();
        var (result, address) = await sessions.ResetPasswordAsync(userId, token, password, cancellationToken);
        if (result.Succeeded)
        {
            emails.NotifyPasswordChanged(address!);
        }

        return result;
    }
}
