using GameOver.ArchitectureTests.HandlerFixtures.Orders.Application;

namespace GameOver.ArchitectureTests.HandlerFixtures.Invoices.Application;

public sealed class InvoiceCaller
{
    public PlaceOrderHandler? Handler { get; set; }
}

public sealed class NestedHolder
{
    public sealed class Inner
    {
        public PlaceOrderHandler? Handler { get; set; }
    }
}

public sealed class GenericHolder
{
    public List<PlaceOrderHandler>? Handlers { get; set; }
}
