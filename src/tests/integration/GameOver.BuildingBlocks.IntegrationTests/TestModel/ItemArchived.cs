using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Events;
using GameOver.BuildingBlocks.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.IntegrationTests.TestModel;

public sealed record ItemArchived(Guid FamilyId, Guid ItemId) : IIntegrationEvent;

// Declared without a handler.
public sealed record ItemRestored(Guid FamilyId, Guid ItemId) : IIntegrationEvent;

public sealed record ItemArchivedDelivery(
    ItemArchived Event,
    Caller Caller,
    IReadOnlyList<Guid> FamilyIds,
    IReadOnlyDictionary<Guid, bool> VisibleItems
);

public sealed class OutboxProbe
{
    public bool FailHandler { get; set; }

    public bool FailRestoredMapping { get; set; }

    /// <summary>Cancelled by the handler while it runs, simulating a job that is stopped during a delivery.</summary>
    public CancellationTokenSource? CancelDuringHandler { get; set; }

    public List<ItemArchivedDelivery> Deliveries { get; } = [];
}

public sealed class RecordingItemArchivedHandler : IIntegrationEventHandler<ItemArchived>
{
    private readonly OutboxProbe _probe;
    private readonly ICallerContext _caller;
    private readonly TestDbContext _context;

    public RecordingItemArchivedHandler(OutboxProbe probe, ICallerContext caller, TestDbContext context)
    {
        _probe = probe;
        _caller = caller;
        _context = context;
    }

    public async Task Handle(ItemArchived integrationEvent, CancellationToken cancellationToken)
    {
        if (_probe.FailHandler)
            throw new InvalidOperationException("Handler failure requested by the test.");

        if (_probe.CancelDuringHandler is { } cancellation)
            await cancellation.CancelAsync();
        cancellationToken.ThrowIfCancellationRequested();

        // Archived items are hidden by their own filter; only the family scope is of interest here.
        var items = await _context
            .Items.IgnoreQueryFilters([TestDbContext.NotArchivedFilter])
            .ToDictionaryAsync(item => item.Id, item => item.IsArchived, cancellationToken);
        _probe.Deliveries.Add(new ItemArchivedDelivery(integrationEvent, _caller.Caller, _caller.FamilyIds, items));
    }
}
