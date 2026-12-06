using GameOver.ArchitectureTests.HandlerFixtures.Orders.Application;

namespace GameOver.ArchitectureTests.HandlerFixtures.Orders.Api;

public sealed class OrderEndpoint
{
    public PlaceOrderHandler? Handler { get; set; }
}
