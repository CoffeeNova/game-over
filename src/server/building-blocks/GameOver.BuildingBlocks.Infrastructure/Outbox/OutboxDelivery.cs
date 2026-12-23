using GameOver.BuildingBlocks.Infrastructure.Events;
using GameOver.BuildingBlocks.Infrastructure.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GameOver.BuildingBlocks.Infrastructure.Outbox;

internal sealed class OutboxDelivery<TContext> : IOutboxDelivery<TContext>
    where TContext : DbContext
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IIntegrationEventDispatcher _dispatcher;
    private readonly ILogger<OutboxDelivery<TContext>> _logger;

    public OutboxDelivery(
        IServiceScopeFactory scopeFactory,
        IIntegrationEventDispatcher dispatcher,
        ILogger<OutboxDelivery<TContext>> logger
    )
    {
        _scopeFactory = scopeFactory;
        _dispatcher = dispatcher;
        _logger = logger;
    }

    public async Task<DeliveryResult> Deliver(Guid messageId, CancellationToken cancellationToken)
    {
        try
        {
            // A missing row was delivered by another run.
            return await Find(messageId, cancellationToken) is { } message
                ? await Deliver(message, cancellationToken)
                : DeliveryResult.Delivered;
        }
#pragma warning disable CA1031 // The change is already committed and the row stays stored for a later attempt (ADR-0031).
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogDeliveryFailure(messageId, exception);
            return DeliveryResult.Failed;
        }
    }

    // No connection is held while the handlers run: the row is read and settled in scopes of their own.
    private async Task<DeliveryResult> Deliver(OutboxMessage message, CancellationToken cancellationToken)
    {
        var result = await _dispatcher.Dispatch(
            message.EventName,
            message.FamilyId,
            message.Payload,
            cancellationToken
        );
        if (result is DeliveryResult.Delivered && await TryDelete(message.Id, cancellationToken))
            return DeliveryResult.Delivered;

        await RecordFailure(message, cancellationToken);
        return DeliveryResult.Failed;
    }

    private async Task<OutboxMessage?> Find(Guid messageId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await Messages(scope)
            .AsNoTracking()
            .FirstOrDefaultAsync(message => message.Id == messageId, cancellationToken);
    }

    private async Task<bool> TryDelete(Guid messageId, CancellationToken cancellationToken)
    {
        try
        {
            await Delete(messageId, cancellationToken);
            return true;
        }
#pragma warning disable CA1031 // A row that stays stored is delivered again, so it counts as a failed attempt (ADR-0031).
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogDeliveryFailure(messageId, exception);
            return false;
        }
    }

    private async Task Delete(Guid messageId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await Messages(scope).Where(message => message.Id == messageId).ExecuteDeleteAsync(cancellationToken);
    }

    private async Task RecordFailure(OutboxMessage failed, CancellationToken cancellationToken)
    {
        _logger.LogError(
            "Integration event {MessageId} ({EventName}) was not delivered. Failed attempts: {FailedAttempts}.",
            failed.Id,
            failed.EventName,
            failed.FailedAttempts + 1
        );
        await using var scope = _scopeFactory.CreateAsyncScope();
        await Messages(scope)
            .Where(message => message.Id == failed.Id)
            .ExecuteUpdateAsync(
                update => update.SetProperty(message => message.FailedAttempts, message => message.FailedAttempts + 1),
                cancellationToken
            );
    }

    private void LogDeliveryFailure(Guid messageId, Exception exception) =>
        _logger.LogError(
            "Delivering integration event {MessageId} failed with {ExceptionType}. Stack trace: {ExceptionStackTrace}",
            messageId,
            exception.TypeName,
            exception.StackFramesWithoutFiles
        );

    private static DbSet<OutboxMessage> Messages(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<TContext>().Set<OutboxMessage>();
}
