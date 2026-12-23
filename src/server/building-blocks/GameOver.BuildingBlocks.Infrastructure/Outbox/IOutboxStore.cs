using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Outbox;

// ReSharper disable once UnusedTypeParameter : Selects the module's context in dependency injection.
internal interface IOutboxStore<TContext>
    where TContext : DbContext
{
    // Adds the integration events of the domain events to the context without saving and returns the message IDs.
    IReadOnlyList<Guid> Add(IReadOnlyList<IDomainEvent> domainEvents);

    void Discard(IReadOnlyList<Guid> messageIds);
}
