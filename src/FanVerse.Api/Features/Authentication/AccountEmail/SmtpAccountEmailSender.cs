using System.Net.Sockets;
using FanVerse.Api.Features.Authentication.Registration;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace FanVerse.Api.Features.Authentication.AccountEmail;

public interface IAccountEmailSender
{
    Task SendAsync(string address, string subject, string text, CancellationToken cancellationToken);
}

internal sealed class AccountEmailDeliveryException(Exception innerException)
    : Exception("Account email delivery failed.", innerException);

internal sealed class SmtpAccountEmailSender(IOptions<RegistrationOptions> options) : IAccountEmailSender
{
    public async Task SendAsync(string address, string subject, string text, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var message = new MimeMessage { Subject = subject, Body = new TextPart("plain") { Text = text } };
        message.From.Add(MailboxAddress.Parse(settings.FromAddress));
        message.To.Add(new MailboxAddress("", address));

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
            throw new AccountEmailDeliveryException(exception);
        }
    }
}
