using System.CodeDom.Compiler;
using GameOver.ArchitectureTests.HandlerFixtures.Orders.Application;

namespace GameOver.ArchitectureTests.HandlerFixtures.Host;

public sealed class HandWrittenRegistration
{
    public PlaceOrderHandler? Handler { get; set; }
}

[GeneratedCode("Mediator.SourceGenerator", "3.0.0.0")]
public sealed class GeneratedRegistration
{
    public PlaceOrderHandler? Handler { get; set; }
}

[GeneratedCode("Mediator.SourceGenerator", "3.0.0.0")]
public sealed class GeneratedWithNested
{
    public sealed class Inner
    {
        public PlaceOrderHandler? Handler { get; set; }
    }
}

[GeneratedCode("SomeOtherGenerator", "1.0.0.0")]
public sealed class OtherGeneratorRegistration
{
    public PlaceOrderHandler? Handler { get; set; }
}
