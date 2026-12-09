using GameOver.BuildingBlocks.Application.Events;
using GameOver.BuildingBlocks.Contracts.Localization;
using GameOver.Identity.Domain.Verification;
using GameOver.Notifications.Contracts.Email;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Application.Verification;

internal sealed class VerificationEmailRequestedHandler : IDomainEventHandler<VerificationEmailRequested>
{
    private readonly IEmailNotifications _notifications;
    private readonly EmailVerificationOptions _options;

    public VerificationEmailRequestedHandler(
        IEmailNotifications notifications,
        IOptions<EmailVerificationOptions> options
    )
    {
        _notifications = notifications;
        _options = options.Value;
    }

    public Task Handle(VerificationEmailRequested domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var locale = Locale.Match(domainEvent.Locale) ?? Locale.Default;
        var link = VerificationLink.For(_options.PublicBaseUrl, domainEvent.Token, locale);
        _notifications.QueueVerificationEmail(new VerificationEmail(domainEvent.Email, locale, link));
        return Task.CompletedTask;
    }
}
