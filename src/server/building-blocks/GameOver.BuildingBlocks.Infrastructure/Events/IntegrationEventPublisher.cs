using GameOver.BuildingBlocks.Application.Events;
using GameOver.BuildingBlocks.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GameOver.BuildingBlocks.Infrastructure.Events;

internal sealed class IntegrationEventPublisher : IIntegrationEventPublisher
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<IntegrationEventPublisher> _logger;

    public IntegrationEventPublisher(IServiceProvider serviceProvider, ILogger<IntegrationEventPublisher> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public async Task Publish<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : IIntegrationEvent
    {
        var handlers = ResolveHandlers<TEvent>();
        foreach (var handler in handlers)
            await Invoke(handler, integrationEvent, cancellationToken);
    }

    private IReadOnlyList<IIntegrationEventHandler<TEvent>> ResolveHandlers<TEvent>()
        where TEvent : IIntegrationEvent
    {
        try
        {
            return [.. _serviceProvider.GetServices<IIntegrationEventHandler<TEvent>>()];
        }
#pragma warning disable CA1031 // The request is already committed; a handler that cannot be created is logged (ADR-0014).
        catch (Exception)
#pragma warning restore CA1031
        {
            _logger.LogError("Creating integration event handlers for {EventType} failed.", typeof(TEvent).Name);
            return [];
        }
    }

    private async Task Invoke<TEvent>(
        IIntegrationEventHandler<TEvent> handler,
        TEvent integrationEvent,
        CancellationToken cancellationToken
    )
        where TEvent : IIntegrationEvent
    {
        try
        {
            await handler.Handle(integrationEvent, cancellationToken);
        }
#pragma warning disable CA1031 // The request is already committed; a failing handler is logged and must not fail it (ADR-0014).
        catch (Exception)
#pragma warning restore CA1031
        {
            _logger.LogError(
                "Integration event handler {HandlerType} failed for {EventType}.",
                handler.GetType().Name,
                typeof(TEvent).Name
            );
        }
    }
}
