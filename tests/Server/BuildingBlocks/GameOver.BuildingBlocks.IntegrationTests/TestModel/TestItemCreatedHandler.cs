using GameOver.BuildingBlocks.Application.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.IntegrationTests.TestModel;

public sealed class EventProbe
{
    public bool ThrowOnHandle { get; set; }

    public bool FailHandlerCreation { get; set; }

    /// <summary>Cancels <see cref="Cancellation"/> after the first handled event, simulating a client abort after commit.</summary>
    public bool CancelAfterFirst { get; set; }

    public CancellationTokenSource Cancellation { get; } = new();

    public List<(Guid Id, bool RowExisted)> Received { get; } = [];
}

public sealed class TestItemCreatedHandler : IDomainEventHandler<TestItemCreated>
{
    private readonly EventProbe _probe;
    private readonly IServiceScopeFactory _scopeFactory;

    public TestItemCreatedHandler(EventProbe probe, IServiceScopeFactory scopeFactory)
    {
        _probe = probe;
        _scopeFactory = scopeFactory;
    }

    public async Task Handle(TestItemCreated domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (_probe.ThrowOnHandle)
            throw new InvalidOperationException("Handler failure requested by the test.");

        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        var exists = await context.Items.IgnoreQueryFilters().AnyAsync(e => e.Id == domainEvent.Id, cancellationToken);
        _probe.Received.Add((domainEvent.Id, exists));
        if (_probe.CancelAfterFirst)
            await _probe.Cancellation.CancelAsync();
    }
}

public sealed class CreationFailingTestItemCreatedHandler : IDomainEventHandler<TestItemCreated>
{
    // ReSharper disable once ParameterOnlyUsedForPreconditionCheck.Local : Failing at creation is the purpose of this handler.
    public CreationFailingTestItemCreatedHandler(EventProbe probe)
    {
        ArgumentNullException.ThrowIfNull(probe);
        if (probe.FailHandlerCreation)
            throw new InvalidOperationException("Handler creation failure requested by the test.");
    }

    public Task Handle(TestItemCreated domainEvent, CancellationToken cancellationToken) => Task.CompletedTask;
}
