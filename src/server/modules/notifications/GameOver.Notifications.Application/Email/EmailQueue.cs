using System.Threading.Channels;
using GameOver.Notifications.Contracts.Email;
using Microsoft.Extensions.Logging;

namespace GameOver.Notifications.Application.Email;

internal sealed class EmailQueue : IEmailNotifications
{
    private const int Capacity = 1000;

    private readonly Channel<QueuedEmail> _channel;
    private readonly ILogger<EmailQueue> _logger;

    public EmailQueue(ILogger<EmailQueue> logger)
    {
        _logger = logger;
        var options = new BoundedChannelOptions(Capacity)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
        };
        _channel = Channel.CreateBounded<QueuedEmail>(options, LogDropped);
    }

    public ChannelReader<QueuedEmail> Reader => _channel.Reader;

    public void QueueVerificationEmail(VerificationEmail email)
    {
        ArgumentNullException.ThrowIfNull(email);
        var content = EmailRenderer.Render(EmailKind.Verification, email.Locale, email.Link);
        _channel.Writer.TryWrite(new QueuedEmail(Guid.CreateVersion7(), EmailKind.Verification, email.To, content));
    }

    public void QueueAccountExistsNotice(AccountExistsNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        var content = EmailRenderer.Render(EmailKind.AccountExists, notice.Locale, link: null);
        _channel.Writer.TryWrite(new QueuedEmail(Guid.CreateVersion7(), EmailKind.AccountExists, notice.To, content));
    }

    public void Complete() => _channel.Writer.TryComplete();

    private void LogDropped(QueuedEmail email) =>
        _logger.LogWarning(
            "Email queue is full; dropped a {EmailKind} email with ID {MessageId}.",
            email.Kind,
            email.MessageId
        );
}
