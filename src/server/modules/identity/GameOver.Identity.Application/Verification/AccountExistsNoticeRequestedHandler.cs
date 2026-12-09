using GameOver.BuildingBlocks.Application.Events;
using GameOver.BuildingBlocks.Contracts.Localization;
using GameOver.Identity.Domain.Verification;
using GameOver.Notifications.Contracts.Email;

namespace GameOver.Identity.Application.Verification;

internal sealed class AccountExistsNoticeRequestedHandler : IDomainEventHandler<AccountExistsNoticeRequested>
{
    private readonly IEmailNotifications _notifications;

    public AccountExistsNoticeRequestedHandler(IEmailNotifications notifications)
    {
        _notifications = notifications;
    }

    public Task Handle(AccountExistsNoticeRequested domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var locale = Locale.Match(domainEvent.Locale) ?? Locale.Default;
        _notifications.QueueAccountExistsNotice(new AccountExistsNotice(domainEvent.Email, locale));
        return Task.CompletedTask;
    }
}
