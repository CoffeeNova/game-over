using GameOver.BuildingBlocks.Application.Events;
using GameOver.Families.Contracts.Children;
using GameOver.Families.Domain.Children;

namespace GameOver.Families.Application.Children.RemoveChild;

internal sealed class ChildProfileRemovedHandler : IDomainEventHandler<ChildProfileRemovedDomainEvent>
{
    private readonly IIntegrationEventPublisher _publisher;

    public ChildProfileRemovedHandler(IIntegrationEventPublisher publisher)
    {
        _publisher = publisher;
    }

    public Task Handle(ChildProfileRemovedDomainEvent domainEvent, CancellationToken cancellationToken) =>
        _publisher.Publish(new ChildProfileRemoved(domainEvent.FamilyId, domainEvent.ChildId), cancellationToken);
}
