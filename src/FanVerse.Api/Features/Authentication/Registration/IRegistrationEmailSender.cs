namespace FanVerse.Api.Features.Authentication.Registration;

public interface IRegistrationEmailSender
{
    Task SendAsync(string address, Uri verificationLink, CancellationToken cancellationToken);
}
