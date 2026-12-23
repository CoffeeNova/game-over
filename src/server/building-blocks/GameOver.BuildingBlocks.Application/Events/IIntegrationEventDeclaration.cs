using GameOver.BuildingBlocks.Contracts;
using GameOver.BuildingBlocks.Domain;

namespace GameOver.BuildingBlocks.Application.Events;

public interface IIntegrationEventDeclaration
{
    string Name { get; }

    Type DomainEventType { get; }

    IIntegrationEvent Map(IDomainEvent domainEvent);

    string Serialize(IIntegrationEvent integrationEvent);

    IIntegrationEvent Deserialize(string payload);
}
