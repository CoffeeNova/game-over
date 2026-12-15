using GameOver.BuildingBlocks.Contracts;

namespace GameOver.BuildingBlocks.Application.Events;

public interface IIntegrationEventPublisher
{
    Task Publish<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent;
}
