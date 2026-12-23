using GameOver.BuildingBlocks.Infrastructure.Events;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Outbox;

// Public because the public UnitOfWork takes it in its constructor.
// ReSharper disable once UnusedTypeParameter : Selects the module's context in dependency injection.
public interface IOutboxDelivery<TContext>
    where TContext : DbContext
{
    Task<DeliveryResult> Deliver(Guid messageId, CancellationToken cancellationToken);
}
