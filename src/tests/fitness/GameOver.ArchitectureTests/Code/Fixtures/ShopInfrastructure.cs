using GameOver.ArchitectureTests.Fixtures.Billing.Contracts;
using GameOver.ArchitectureTests.Fixtures.Billing.Domain;
using GameOver.ArchitectureTests.Fixtures.BuildingBlocks.Infrastructure;
using GameOver.ArchitectureTests.Fixtures.Shop.Application;

namespace GameOver.ArchitectureTests.Fixtures.Shop.Infrastructure;

public sealed class ShopStore;

public sealed class CrossModuleInfrastructure
{
    public BillingEntity? Other { get; set; }
}

public sealed class CrossModuleContractsInfrastructure
{
    public IBillingContract? Contract { get; set; }
}

public sealed class OwnModuleInfrastructure
{
    public ShopService? Own { get; set; }

    public SharedStore? BuildingBlock { get; set; }
}
