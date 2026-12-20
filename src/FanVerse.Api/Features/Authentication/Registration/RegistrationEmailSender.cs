using FanVerse.Api.Features.Authentication.AccountEmail;
namespace FanVerse.Api.Features.Authentication.Registration;

internal sealed class RegistrationEmailSender(IAccountEmailSender sender) : IRegistrationEmailSender
{
    public async Task SendAsync(string address, Uri verificationLink, CancellationToken cancellationToken)
    {
        try
        {
            await sender.SendAsync(address, "Create your FanVerse account",
                $"Open this link within 30 minutes to choose your password:\n\n{verificationLink.AbsoluteUri}" +
                "\n\nIf you already have an account or did not request this email, you can ignore it.", cancellationToken);
        }
        catch (AccountEmailDeliveryException exception)
        {
            throw new RegistrationEmailDeliveryException(exception.InnerException!);
        }
    }
}
