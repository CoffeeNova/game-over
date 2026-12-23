using GameOver.BuildingBlocks.Infrastructure.Events;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Outbox;

internal sealed class OutboxRetryJob<TContext> : ICleanupJob
    where TContext : DbContext
{
    private readonly TContext _context;
    private readonly IOutboxDelivery<TContext> _delivery;
    private readonly TimeProvider _timeProvider;

    // Keeps the job away from an event that a request is still delivering.
    private const int MinimumAgeMinutes = 5;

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

    public async Task<CleanupJobResult> Run(CancellationToken cancellationToken)
    {
        if (_context.Model.FindEntityType(typeof(OutboxMessage)) is null)
            return new CleanupCompleted();

        var failed = 0;
        foreach (var messageId in await UndeliveredIds(cancellationToken))
        {
            if (await _delivery.Deliver(messageId, cancellationToken) is DeliveryResult.Failed)
                failed++;
        }

        if (failed > 0)
            return new CleanupIncompleteError(failed);

        return new CleanupCompleted();
    }

    private Task<List<Guid>> UndeliveredIds(CancellationToken cancellationToken)
    {
        var newest = _timeProvider.GetUtcNow().AddMinutes(-MinimumAgeMinutes);
        return _context
            .Set<OutboxMessage>()
            .Where(message => message.OccurredAt <= newest)
            .OrderBy(message => message.OccurredAt)
            .ThenBy(message => message.Id)
            .Select(message => message.Id)
            .ToListAsync(cancellationToken);
    }
}
