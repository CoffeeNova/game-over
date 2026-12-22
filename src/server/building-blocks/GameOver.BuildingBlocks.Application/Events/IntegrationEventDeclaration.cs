using System.Text.Json;
using GameOver.BuildingBlocks.Contracts;
using GameOver.BuildingBlocks.Domain;

namespace GameOver.BuildingBlocks.Application.Events;

internal sealed class IntegrationEventDeclaration<TDomainEvent, TEvent> : IIntegrationEventDeclaration
    where TDomainEvent : IDomainEvent
    where TEvent : IIntegrationEvent
{
    private readonly Func<TDomainEvent, TEvent> _map;

    public IntegrationEventDeclaration(string name, Func<TDomainEvent, TEvent> map)
    {
        Name = name;
        _map = map;
    }

    public string Name { get; }

    public Type DomainEventType => typeof(TDomainEvent);

    public Type EventType => typeof(TEvent);

    public IIntegrationEvent Map(IDomainEvent domainEvent) => _map((TDomainEvent)domainEvent);

    public string Serialize(IIntegrationEvent integrationEvent) =>
        JsonSerializer.Serialize((TEvent)integrationEvent, IntegrationEventJson.Options);

    public IIntegrationEvent Deserialize(string payload) =>
        JsonSerializer.Deserialize<TEvent>(payload, IntegrationEventJson.Options)
        ?? throw new JsonException($"The payload of {Name} is null.");
}
