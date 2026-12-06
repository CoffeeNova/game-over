using GameOver.BuildingBlocks.Domain;

namespace GameOver.BuildingBlocks.Application.Events;

/// <summary>
/// Calls the handlers of one domain event type. Registered per event type, keyed by the event's <see cref="Type"/>, by
/// <c>AddDomainEventHandler</c>.
/// </summary>
public interface IDomainEventInvoker
{
    Task Invoke(IDomainEvent domainEvent, CancellationToken cancellationToken);
}
