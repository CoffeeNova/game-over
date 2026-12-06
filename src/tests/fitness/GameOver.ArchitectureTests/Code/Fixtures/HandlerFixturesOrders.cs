using Mediator;

namespace GameOver.ArchitectureTests.HandlerFixtures.Orders.Application;

public sealed record PlaceOrder : ICommand<int>;

public sealed class PlaceOrderHandler : ICommandHandler<PlaceOrder, int>
{
    public ValueTask<int> Handle(PlaceOrder command, CancellationToken cancellationToken) => ValueTask.FromResult(0);
}

public sealed class OrderService
{
    public PlaceOrderHandler? Handler { get; set; }
}
