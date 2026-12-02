using GameOver.ArchitectureTests.HandlerFixtures.BuildingBlocks.Application;
using GameOver.ArchitectureTests.HandlerFixtures.Orders.Application;

namespace GameOver.ArchitectureTests.HandlerFixtures.Invoices.Application;

public sealed class RequestCaller
{
    public GetOrderHandler? Handler { get; set; }
}

public sealed class QueryCaller
{
    public CountOrdersHandler? Handler { get; set; }
}

public sealed class NotificationCaller
{
    public OrderPlacedHandler? Handler { get; set; }
}

public sealed class StreamCaller
{
    public StreamOrdersHandler? Handler { get; set; }
}

public sealed class LookalikeCaller
{
    public LookalikeHandler? Handler { get; set; }
}

public sealed class BuildingBlockHandlerCaller
{
    public SharedCommandHandler? Handler { get; set; }
}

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
