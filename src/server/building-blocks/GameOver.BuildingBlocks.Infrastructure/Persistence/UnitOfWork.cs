using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Commits one module's <see cref="DbContext"/>, then dispatches the domain events of the saved aggregates.
/// When a command began an explicit transaction (for example to hold an advisory lock), it is committed too, before
/// the events are dispatched. An open transaction that is never committed is rolled back when the context is disposed.
/// </summary>
public sealed class UnitOfWork<TContext> : IUnitOfWork
    where TContext : DbContext
{
    private readonly TContext _context;
    private readonly DomainEventDispatcher _dispatcher;

    public UnitOfWork(TContext context, DomainEventDispatcher dispatcher)
    {
        _context = context;
        _dispatcher = dispatcher;
    }

    public async Task SaveChanges(CancellationToken cancellationToken)
    {
        var aggregates = _context.ChangeTracker.Entries<AggregateRoot>().Select(entry => entry.Entity).ToList();
        var domainEvents = aggregates.SelectMany(aggregate => aggregate.DomainEvents).ToList();
        foreach (var aggregate in aggregates)
            aggregate.ClearDomainEvents();

        await _context.SaveChangesAsync(cancellationToken);
        if (_context.Database.CurrentTransaction is { } transaction)
            await transaction.CommitAsync(cancellationToken);

        // The changes are committed; a request aborted from now on must not skip their side effects.
        foreach (var domainEvent in domainEvents)
            await _dispatcher.Dispatch(domainEvent, CancellationToken.None);
    }
}
