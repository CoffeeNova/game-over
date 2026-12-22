using GameOver.BuildingBlocks.Infrastructure.Events;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Outbox;

// Public because the public UnitOfWork takes it in its constructor.
public interface IOutboxDelivery<TContext>
    where TContext : DbContext
{
    Task<DeliveryResult> Deliver(Guid messageId, CancellationToken cancellationToken);
}
