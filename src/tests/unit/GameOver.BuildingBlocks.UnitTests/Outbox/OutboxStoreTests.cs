using GameOver.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.UnitTests.Outbox;

public sealed class OutboxStoreTests
{
    [Test]
    public async Task Add_Throws_WhenContextHasNoOutbox()
    {
        // Arrange
        await using var provider = UnreachableOutbox.Services();
        await using var scope = provider.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IOutboxStore<UnreachableOutbox.NoOutboxDbContext>>();

        // Act and Assert
        var exception = Should.Throw<InvalidOperationException>(() =>
            store.Add([new UnreachableOutbox.NoteAddedDomainEvent(Guid.NewGuid())])
        );
        exception.Message.ShouldContain(nameof(UnreachableOutbox.NoOutboxDbContext));
        exception.Message.ShouldContain(UnreachableOutbox.NoteAddedName);
    }

    [Test]
    public async Task Add_ReturnsNoMessage_WhenDomainEventIsNotDeclared()
    {
        // Arrange
        await using var provider = UnreachableOutbox.Services();
        await using var scope = provider.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IOutboxStore<UnreachableOutbox.NoteDbContext>>();

        // Act
        var messageIds = store.Add([new UnreachableOutbox.NoteRenamedDomainEvent(Guid.NewGuid())]);

        // Assert
        messageIds.ShouldBeEmpty();
    }

    [Test]
    public async Task Add_AddsNoMessage_WhenOneMappingThrows()
    {
        // Arrange
        await using var provider = UnreachableOutbox.Services();
        await using var scope = provider.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IOutboxStore<UnreachableOutbox.NoteDbContext>>();
        var context = scope.ServiceProvider.GetRequiredService<UnreachableOutbox.NoteDbContext>();

        // Act and Assert
        Should.Throw<InvalidOperationException>(() =>
            store.Add([
                new UnreachableOutbox.NoteAddedDomainEvent(Guid.NewGuid()),
                new UnreachableOutbox.NoteRemovedDomainEvent(Guid.NewGuid()),
            ])
        );
        context.ChangeTracker.Entries().ShouldBeEmpty();
    }
}
