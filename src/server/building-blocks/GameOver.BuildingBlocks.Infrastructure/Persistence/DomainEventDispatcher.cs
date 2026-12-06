using GameOver.BuildingBlocks.Application.Events;
using GameOver.BuildingBlocks.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Passes a domain event to the <see cref="IDomainEventInvoker"/> registered for its runtime type. Events without a
/// registered handler are skipped. Mediator does not support generic notifications, so domain events use this
/// dispatcher instead (ADR-0014).
/// </summary>
public sealed class DomainEventDispatcher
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
