using GameOver.BuildingBlocks.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.Application.Events;

internal sealed class IntegrationEventSubscription<TEvent, THandler> : IIntegrationEventSubscription
    where TEvent : IIntegrationEvent
    where THandler : class, IIntegrationEventHandler<TEvent>
{
    public string HandlerName => typeof(THandler).Name;

    // Resolved by its own key, so a handler that cannot be created does not affect the others.
    public Task Handle(
        IServiceProvider scope,
        IIntegrationEvent integrationEvent,
        CancellationToken cancellationToken
    ) =>
        scope
            .GetRequiredKeyedService<IIntegrationEventHandler<TEvent>>(typeof(THandler))
            .Handle((TEvent)integrationEvent, cancellationToken);
}
