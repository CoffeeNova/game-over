using GameOver.BuildingBlocks.Contracts;

namespace GameOver.BuildingBlocks.Application.Events;

/// <summary>
/// One subscriber of an integration event type. Registered per handler, keyed by the event's <see cref="Type"/>, by
/// <c>AddIntegrationEventHandler</c>.
/// </summary>
public interface IIntegrationEventSubscription
{
    string HandlerName { get; }

    Task Handle(IServiceProvider scope, IIntegrationEvent integrationEvent, CancellationToken cancellationToken);
}
