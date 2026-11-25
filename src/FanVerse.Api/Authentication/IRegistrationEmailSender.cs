namespace FanVerse.Api.Authentication;

public interface IRegistrationEmailSender
{
    Task SendAsync(string address, Uri verificationLink, CancellationToken cancellationToken);
}
