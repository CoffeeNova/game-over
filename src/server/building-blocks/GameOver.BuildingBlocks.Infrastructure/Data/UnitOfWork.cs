using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Domain;
using GameOver.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

/// <summary>
/// Commits one module's <see cref="DbContext"/> together with the integration events of the saved aggregates, then
/// dispatches their domain events and delivers the stored integration events (ADR-0031).
/// When a command began an explicit transaction (for example to hold an advisory lock), it is committed too, before
/// the events are dispatched. An open transaction that is never committed is rolled back when the context is disposed.
/// </summary>
public sealed class UnitOfWork<TContext> : IUnitOfWork
    where TContext : DbContext
{
    private readonly TContext _context;
    private readonly DomainEventDispatcher _dispatcher;
    private readonly IOutboxStore<TContext> _outbox;
    private readonly IOutboxDelivery<TContext> _delivery;

    public UnitOfWork(
        TContext context,
        DomainEventDispatcher dispatcher,
        IOutboxStore<TContext> outbox,
        IOutboxDelivery<TContext> delivery
    )
    {
        _context = context;
        _dispatcher = dispatcher;
        _outbox = outbox;
        _delivery = delivery;
    }

    public async Task SaveChanges(CancellationToken cancellationToken)
    {
        var aggregates = _context.ChangeTracker.Entries<AggregateRoot>().Select(entry => entry.Entity).ToList();
        var domainEvents = aggregates.SelectMany(aggregate => aggregate.DomainEvents).ToList();
        // Before the events are cleared, so a mapping that throws loses nothing.
        var messageIds = _outbox.Add(domainEvents);
        foreach (var aggregate in aggregates)
            aggregate.ClearDomainEvents();

        await Commit(cancellationToken);
        await Publish(domainEvents, messageIds);
    }

    private async Task Commit(CancellationToken cancellationToken)
    {
        await _context.SaveChangesAsync(cancellationToken);
        if (_context.Database.CurrentTransaction is { } transaction)
            await transaction.CommitAsync(cancellationToken);
    }

    // The changes are committed; a request aborted from now on must not skip their side effects.
    private async Task Publish(IReadOnlyList<IDomainEvent> domainEvents, IReadOnlyList<Guid> messageIds)
    {
        foreach (var domainEvent in domainEvents)
            await _dispatcher.Dispatch(domainEvent, CancellationToken.None);
        foreach (var messageId in messageIds)
            await _delivery.Deliver(messageId, CancellationToken.None);
    }
}
