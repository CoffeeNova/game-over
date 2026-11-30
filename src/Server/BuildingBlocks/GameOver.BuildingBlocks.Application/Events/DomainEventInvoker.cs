using GameOver.BuildingBlocks.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GameOver.BuildingBlocks.Application.Events;

/// <summary>
/// Runs every handler of <typeparamref name="TEvent"/>. Events are dispatched after commit, so a handler that cannot be
/// created or fails is logged and never fails the request or stops the other handlers (ADR-0014).
/// </summary>
internal sealed partial class DomainEventInvoker<TEvent> : IDomainEventInvoker
    where TEvent : IDomainEvent
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<DomainEventInvoker<TEvent>> _logger;

    public DomainEventInvoker(IServiceProvider serviceProvider, ILogger<DomainEventInvoker<TEvent>> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public async Task Invoke(IDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        var typedEvent = (TEvent)domainEvent;
        IEnumerable<IDomainEventHandler<TEvent>> handlers;
        try
        {
            handlers = [.. _serviceProvider.GetServices<IDomainEventHandler<TEvent>>()];
        }
#pragma warning disable CA1031 // The request is already committed; a handler that cannot be created is logged (ADR-0014).
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogHandlerResolutionFailed(exception, typeof(TEvent).Name);
            return;
        }

        foreach (var handler in handlers)
        {
            try
            {
                await handler.Handle(typedEvent, cancellationToken);
            }
#pragma warning disable CA1031 // The request is already committed; a failing handler is logged and must not fail it (ADR-0014).
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogHandlerFailed(exception, typeof(TEvent).Name, handler.GetType().Name);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Creating domain event handlers for {EventType} failed.")]
    private partial void LogHandlerResolutionFailed(Exception exception, string eventType);

    [LoggerMessage(Level = LogLevel.Error, Message = "Domain event handler {HandlerType} failed for {EventType}.")]
    private partial void LogHandlerFailed(Exception exception, string eventType, string handlerType);
}
