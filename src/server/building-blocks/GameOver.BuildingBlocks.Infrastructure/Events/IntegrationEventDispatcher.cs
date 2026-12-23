using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Events;
using GameOver.BuildingBlocks.Contracts;
using GameOver.BuildingBlocks.Infrastructure.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GameOver.BuildingBlocks.Infrastructure.Events;

internal sealed class IntegrationEventDispatcher : IIntegrationEventDispatcher
{
    private readonly IReadOnlyList<IIntegrationEventDeclaration> _declarations;
    private readonly IServiceProvider _serviceProvider;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<IntegrationEventDispatcher> _logger;

    public IntegrationEventDispatcher(
        IEnumerable<IIntegrationEventDeclaration> declarations,
        IServiceProvider serviceProvider,
        IServiceScopeFactory scopeFactory,
        ILogger<IntegrationEventDispatcher> logger
    )
    {
        _declarations = [.. declarations];
        _serviceProvider = serviceProvider;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<DeliveryResult> Dispatch(
        string name,
        Guid familyId,
        string payload,
        CancellationToken cancellationToken
    )
    {
        if (Read(name, payload) is not { } integrationEvent)
            return DeliveryResult.Failed;

        var result = DeliveryResult.Delivered;
        var subscriptions = _serviceProvider.GetKeyedServices<IIntegrationEventSubscription>(
            integrationEvent.GetType()
        );
        foreach (var subscription in subscriptions)
        {
            if (await Invoke(subscription, familyId, integrationEvent, cancellationToken) is DeliveryResult.Failed)
                result = DeliveryResult.Failed;
        }

        return result;
    }

    private IIntegrationEvent? Read(string name, string payload)
    {
        if (_declarations.FirstOrDefault(candidate => candidate.Name == name) is { } declaration)
            return Deserialize(declaration, payload);

        _logger.LogError("No integration event is declared with the name {EventName}.", name);
        return null;
    }

    private IIntegrationEvent? Deserialize(IIntegrationEventDeclaration declaration, string payload)
    {
        try
        {
            return declaration.Deserialize(payload);
        }
#pragma warning disable CA1031 // An unreadable payload is a failed delivery and stays stored for a later attempt (ADR-0031).
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogUnreadablePayload(declaration.Name, exception);
            return null;
        }
    }

    private async Task<DeliveryResult> Invoke(
        IIntegrationEventSubscription subscription,
        Guid familyId,
        IIntegrationEvent integrationEvent,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await HandleInOwnScope(subscription, familyId, integrationEvent, cancellationToken);
            return DeliveryResult.Delivered;
        }
#pragma warning disable CA1031 // A failing handler must not stop the others; the event is delivered again later (ADR-0031).
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogHandlerFailure(subscription.HandlerName, integrationEvent, exception);
            return DeliveryResult.Failed;
        }
    }

    // One scope per handler: changes that a failed handler left in its DbContext must not be saved by the next one.
    private async Task HandleInOwnScope(
        IIntegrationEventSubscription subscription,
        Guid familyId,
        IIntegrationEvent integrationEvent,
        CancellationToken cancellationToken
    )
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ICallerContextWriter>().Initialize(new SystemCaller(), [familyId]);
        await subscription.Handle(scope.ServiceProvider, integrationEvent, cancellationToken);
    }

    private void LogUnreadablePayload(string eventName, Exception exception) =>
        _logger.LogError(
            "Reading the payload of {EventName} failed with {ExceptionType}. Stack trace: {ExceptionStackTrace}",
            eventName,
            exception.TypeName,
            exception.StackFramesWithoutFiles
        );

    private void LogHandlerFailure(string handlerName, IIntegrationEvent integrationEvent, Exception exception) =>
        _logger.LogError(
            "Integration event handler {HandlerType} failed for {EventType} with {ExceptionType}. Stack trace: {ExceptionStackTrace}",
            handlerName,
            integrationEvent.GetType().Name,
            exception.TypeName,
            exception.StackFramesWithoutFiles
        );
}
