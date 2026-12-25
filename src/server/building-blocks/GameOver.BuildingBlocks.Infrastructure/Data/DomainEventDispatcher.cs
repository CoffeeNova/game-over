using GameOver.BuildingBlocks.Application.Events;
using GameOver.BuildingBlocks.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

internal sealed class DomainEventDispatcher
{
    private readonly IServiceProvider _serviceProvider;

    public DomainEventDispatcher(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public Task Dispatch(IDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var invoker = _serviceProvider.GetKeyedService<IDomainEventInvoker>(domainEvent.GetType());
        return invoker?.Invoke(domainEvent, cancellationToken) ?? Task.CompletedTask;
    }
}
