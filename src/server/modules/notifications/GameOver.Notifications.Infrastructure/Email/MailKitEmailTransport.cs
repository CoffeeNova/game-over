using GameOver.Notifications.Application.Email;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace GameOver.Notifications.Infrastructure.Email;

internal sealed class MailKitEmailTransport : IEmailTransport
{
    private const int TimeoutMilliseconds = 30_000;

    private readonly SmtpOptions _options;

    public MailKitEmailTransport(IOptions<SmtpOptions> options)
    {
        _options = options.Value;
    }

    // Only the status code leaves this method. SMTP replies and MailKit messages often repeat the recipient address,
    // and the protocol logger is never enabled, so nothing else about the exchange is kept.
    public async Task Send(string address, RenderedEmail content, CancellationToken cancellationToken)
    {
        var message = BuildMessage(address, content);
        try
        {
            using var client = new SmtpClient();
            client.Timeout = TimeoutMilliseconds;
            await client.ConnectAsync(_options.Host, _options.Port, SocketOptions(), cancellationToken);
            if (!string.IsNullOrEmpty(_options.UserName))
                await client.AuthenticateAsync(_options.UserName, _options.Password, cancellationToken);

            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(quit: true, cancellationToken);
        }
        catch (SmtpCommandException exception)
        {
            throw new EmailTransportException((int)exception.StatusCode);
        }
        catch (Exception exception) when (exception is SmtpProtocolException or IOException)
        {
            throw new EmailTransportException(statusCode: null);
        }
    }

    private MimeMessage BuildMessage(string address, RenderedEmail content)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_options.SenderName, _options.SenderAddress));
        message.To.Add(MailboxAddress.Parse(address));
        message.Subject = content.Subject;
        message.Body = new BodyBuilder { TextBody = content.TextBody, HtmlBody = content.HtmlBody }.ToMessageBody();
        return message;
    }

    private SecureSocketOptions SocketOptions() =>
        _options.Security switch
        {
            SmtpSecurity.None => SecureSocketOptions.None,
            SmtpSecurity.StartTls => SecureSocketOptions.StartTls,
            SmtpSecurity.SslOnConnect => SecureSocketOptions.SslOnConnect,
            _ => throw new InvalidOperationException("Unknown SMTP security mode."),
        };
}
