using GameOver.BuildingBlocks.Infrastructure.Events;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Outbox;

// ReSharper disable once UnusedTypeParameter : Selects the module's context in dependency injection.
internal interface IOutboxDelivery<TContext>
    where TContext : DbContext
{
    Task<DeliveryResult> Deliver(Guid messageId, CancellationToken cancellationToken);
}
