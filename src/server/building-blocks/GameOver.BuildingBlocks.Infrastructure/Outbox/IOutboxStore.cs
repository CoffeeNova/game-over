using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Outbox;

// Public because the public UnitOfWork takes it in its constructor.
// ReSharper disable once UnusedTypeParameter : Selects the module's context in dependency injection.
public interface IOutboxStore<TContext>
    where TContext : DbContext
{
    /// <summary>
    /// Adds the integration events of <paramref name="domainEvents"/> to the context without saving. Returns the IDs of
    /// every message the context has not saved yet, including those left by a failed save.
    /// </summary>
    IReadOnlyList<Guid> Add(IReadOnlyList<IDomainEvent> domainEvents);
}
