using Mediator;

namespace GameOver.ArchitectureTests.HandlerFixtures.Orders.Application;

// One handler per Mediator handler interface kind besides ICommandHandler (see HandlerFixturesOrders.cs).
public sealed record GetOrder : IRequest<int>;

public sealed class GetOrderHandler : IRequestHandler<GetOrder, int>
{
    public ValueTask<int> Handle(GetOrder request, CancellationToken cancellationToken) => ValueTask.FromResult(0);
}

public sealed record CountOrders : IQuery<int>;

public sealed class CountOrdersHandler : IQueryHandler<CountOrders, int>
{
    public ValueTask<int> Handle(CountOrders query, CancellationToken cancellationToken) => ValueTask.FromResult(0);
}

public sealed record OrderPlaced : INotification;

public sealed class OrderPlacedHandler : INotificationHandler<OrderPlaced>
{
    public ValueTask Handle(OrderPlaced notification, CancellationToken cancellationToken) => ValueTask.CompletedTask;
}

public sealed record StreamOrders : IStreamRequest<int>;

public sealed class StreamOrdersHandler : IStreamRequestHandler<StreamOrders, int>
{
    public IAsyncEnumerable<int> Handle(StreamOrders request, CancellationToken cancellationToken) =>
        AsyncEnumerable.Empty<int>();
}
