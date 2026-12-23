using System.Text.Json;
using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.BuildingBlocks.Application.Events;
using GameOver.BuildingBlocks.Contracts;
using GameOver.BuildingBlocks.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.UnitTests.Events;

public sealed class IntegrationEventDeclarationTests
{
    private readonly Guid _familyId = Guid.NewGuid();

    private const string EventName = "test.note-added";

    [Test]
    public void AddIntegrationEvent_Throws_WhenNameIsDeclaredTwice()
    {
        // Arrange
        var services = new ServiceCollection().AddIntegrationEvent<NoteAddedDomainEvent, NoteAdded>(EventName, Map);

        // Act and Assert
        Should
            .Throw<InvalidOperationException>(() =>
                services.AddIntegrationEvent<NoteRemovedDomainEvent, NoteAdded>(EventName, removed => new NoteAdded(
                    removed.FamilyId,
                    string.Empty
                ))
            )
            .Message.ShouldContain(EventName);
    }

    [Test]
    public void AddIntegrationEvent_Throws_WhenDomainEventIsMappedTwice()
    {
        // Arrange
        var services = new ServiceCollection().AddIntegrationEvent<NoteAddedDomainEvent, NoteAdded>(EventName, Map);

        // Act and Assert
        Should
            .Throw<InvalidOperationException>(() =>
                services.AddIntegrationEvent<NoteAddedDomainEvent, NoteAdded>("test.other", Map)
            )
            .Message.ShouldContain(nameof(NoteAddedDomainEvent));
    }

    [Test]
    public void Map_ReturnsIntegrationEvent_WhenDomainEventIsGiven()
    {
        // Act
        var integrationEvent = Declaration().Map(new NoteAddedDomainEvent(_familyId, "text"));

        // Assert
        integrationEvent.ShouldBe(new NoteAdded(_familyId, "text"));
    }

    [Test]
    public void Deserialize_ReturnsEqualEvent_WhenPayloadWasSerialized()
    {
        // Arrange
        var declaration = Declaration();
        var original = new NoteAdded(_familyId, "text");

        // Act
        var restored = declaration.Deserialize(declaration.Serialize(original));

        // Assert
        restored.ShouldBe(original);
    }

    [Test]
    public void Serialize_WritesPropertyNames_WhenEventIsSerialized()
    {
        // Act
        var payload = Declaration().Serialize(new NoteAdded(_familyId, "text"));

        // Assert
        payload.ShouldBe($$"""{"FamilyId":"{{_familyId}}","Content":"text"}""");
    }

    [Test]
    public void Deserialize_Throws_WhenPayloadIsNull()
    {
        // Arrange
        var declaration = Declaration();

        // Act and Assert
        Should.Throw<JsonException>(() => declaration.Deserialize("null"));
    }

    [Test]
    public void Deserialize_Throws_WhenPropertyIsMissing()
    {
        // Arrange
        var declaration = Declaration();

        // Act and Assert
        Should.Throw<JsonException>(() => declaration.Deserialize($$"""{"FamilyId":"{{_familyId}}"}"""));
    }

    [Test]
    public void Deserialize_Throws_WhenRequiredPropertyIsNull()
    {
        // Arrange
        var declaration = Declaration();

        // Act and Assert
        Should.Throw<JsonException>(() => declaration.Deserialize($$"""{"FamilyId":"{{_familyId}}","Content":null}"""));
    }

    [Test]
    public void Deserialize_ReturnsEvent_WhenPayloadHasUnknownProperty()
    {
        // Act
        var restored = Declaration().Deserialize($$"""{"FamilyId":"{{_familyId}}","Content":"text","Extra":1}""");

        // Assert
        restored.ShouldBe(new NoteAdded(_familyId, "text"));
    }

    private static IIntegrationEventDeclaration Declaration()
    {
        using var provider = new ServiceCollection()
            .AddIntegrationEvent<NoteAddedDomainEvent, NoteAdded>(EventName, Map)
            .BuildServiceProvider();
        return provider.GetRequiredService<IIntegrationEventDeclaration>();
    }

    private static NoteAdded Map(NoteAddedDomainEvent added) => new(added.FamilyId, added.Content);

    private sealed record NoteAddedDomainEvent(Guid FamilyId, string Content) : IDomainEvent;

    private sealed record NoteRemovedDomainEvent(Guid FamilyId) : IDomainEvent;

    internal sealed record NoteAdded(Guid FamilyId, string Content) : IIntegrationEvent;
}
