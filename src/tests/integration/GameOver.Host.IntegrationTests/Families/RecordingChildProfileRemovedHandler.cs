using System.Collections.Concurrent;
using GameOver.BuildingBlocks.Application.Events;
using GameOver.Families.Contracts.Children;

namespace GameOver.Host.IntegrationTests.Families;

internal sealed class RecordingChildProfileRemovedHandler : IIntegrationEventHandler<ChildProfileRemoved>
{
    private readonly ConcurrentQueue<ChildProfileRemoved> _events;

    public RecordingChildProfileRemovedHandler(ConcurrentQueue<ChildProfileRemoved> events)
    {
        _events = events;
    }

    public Task Handle(ChildProfileRemoved integrationEvent, CancellationToken cancellationToken)
    {
        _events.Enqueue(integrationEvent);
        return Task.CompletedTask;
    }
}
