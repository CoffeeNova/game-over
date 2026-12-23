using GameOver.BuildingBlocks.Contracts;

namespace GameOver.BuildingBlocks.Application.Events;

// Registered per handler by AddIntegrationEventHandler, keyed by the event type.
public interface IIntegrationEventSubscription
{
    string HandlerName { get; }

    Task Handle(IServiceProvider scope, IIntegrationEvent integrationEvent, CancellationToken cancellationToken);
}
