using System.Net.Sockets;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace FanVerse.Api.Authentication;

internal sealed class SmtpRegistrationEmailSender(IOptions<RegistrationOptions> options)
    : IRegistrationEmailSender
{
    public async Task SendAsync(string address, Uri verificationLink, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(settings.FromAddress));
        message.To.Add(new MailboxAddress("", address));
        message.Subject = "Create your FanVerse account";
        message.Body = new TextPart("plain")
        {
            Text = $"Open this link within 30 minutes to choose your password:\n\n{verificationLink.AbsoluteUri}" +
                "\n\nIf you already have an account or did not request this email, you can ignore it."
        };

        using var client = new SmtpClient { Timeout = 10_000 };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            await client.ConnectAsync(settings.SmtpHost, settings.SmtpPort, SecureSocketOptions.StartTls, timeout.Token);
            await client.AuthenticateAsync(settings.SmtpUsername, settings.SmtpPassword, timeout.Token);
            await client.SendAsync(FormatOptions.Default, new SmtpSendRequest(message), timeout.Token);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested &&
            exception is IOException or SocketException or AuthenticationException or SslHandshakeException or
                CommandException or ProtocolException or NotSupportedException or OperationCanceledException)
        {
            throw new RegistrationEmailDeliveryException(exception);
        }
    }
}
