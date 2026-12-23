using GameOver.BuildingBlocks.Application.Events;
using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Outbox;

internal sealed class OutboxStore<TContext> : IOutboxStore<TContext>
    where TContext : DbContext
{
    private readonly TContext _context;
    private readonly IReadOnlyList<IIntegrationEventDeclaration> _declarations;
    private readonly TimeProvider _timeProvider;

    public OutboxStore(
        TContext context,
        IEnumerable<IIntegrationEventDeclaration> declarations,
        TimeProvider timeProvider
    )
    {
        _context = context;
        _declarations = [.. declarations];
        _timeProvider = timeProvider;
    }

    public IReadOnlyList<Guid> Add(IReadOnlyList<IDomainEvent> domainEvents)
    {
        // Everything is mapped before the first row is added, so a mapping that throws leaves the context unchanged.
        var messages = domainEvents.Select(ToMessage).OfType<OutboxMessage>().ToList();
        _context.AddRange(messages);
        return [.. messages.Select(message => message.Id)];
    }

    public void Discard(IReadOnlyList<Guid> messageIds)
    {
        var entries = _context
            .ChangeTracker.Entries<OutboxMessage>()
            .Where(entry => messageIds.Contains(entry.Entity.Id));
        foreach (var entry in entries.ToList())
            entry.State = EntityState.Detached;
    }

    private OutboxMessage? ToMessage(IDomainEvent domainEvent)
    {
        var declaration = _declarations.FirstOrDefault(candidate => candidate.DomainEventType == domainEvent.GetType());
        if (declaration is null)
            return null;

        if (_context.Model.FindEntityType(typeof(OutboxMessage)) is null)
            throw MissingOutbox(declaration.Name);

        var integrationEvent = declaration.Map(domainEvent);
        var payload = declaration.Serialize(integrationEvent);
        return OutboxMessage.Create(declaration.Name, integrationEvent.FamilyId, payload, _timeProvider.GetUtcNow());
    }

    private static InvalidOperationException MissingOutbox(string eventName) =>
        new(
            $"{typeof(TContext).Name} cannot store {eventName}: call {nameof(OutboxModelBuilderExtensions.AddOutbox)} in OnModelCreating and add a migration."
        );
}
