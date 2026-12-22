using GameOver.BuildingBlocks.Infrastructure.Events;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Outbox;

internal sealed class OutboxRetryJob<TContext> : ICleanupJob
    where TContext : DbContext
{
    // Keeps the job away from an event that a request is still delivering.
    private static readonly TimeSpan _minimumAge = TimeSpan.FromMinutes(5);

    private readonly TContext _context;
    private readonly IOutboxDelivery<TContext> _delivery;
    private readonly TimeProvider _timeProvider;

    public OutboxRetryJob(
        TContext context,
        IOutboxDelivery<TContext> delivery,
        TimeProvider timeProvider,
        string schema
    )
    {
        _context = context;
        _delivery = delivery;
        _timeProvider = timeProvider;
        Name = $"{schema}-outbox";
    }

    public string Name { get; }

    public async Task Run(CancellationToken cancellationToken)
    {
        if (_context.Model.FindEntityType(typeof(OutboxMessage)) is null)
            return;

        var failed = 0;
        foreach (var messageId in await UndeliveredIds(cancellationToken))
        {
            if (await _delivery.Deliver(messageId, cancellationToken) is DeliveryResult.Failed)
                failed++;
        }

        if (failed > 0)
            throw new InvalidOperationException($"{Name} could not deliver {failed} integration events.");
    }

    private Task<List<Guid>> UndeliveredIds(CancellationToken cancellationToken)
    {
        var newest = _timeProvider.GetUtcNow() - _minimumAge;
        return _context
            .Set<OutboxMessage>()
            .Where(message => message.OccurredAt <= newest)
            .OrderBy(message => message.OccurredAt)
            .ThenBy(message => message.Id)
            .Select(message => message.Id)
            .ToListAsync(cancellationToken);
    }
}
