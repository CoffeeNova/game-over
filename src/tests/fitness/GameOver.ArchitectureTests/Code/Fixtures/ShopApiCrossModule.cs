using GameOver.ArchitectureTests.Fixtures.Billing.Contracts;
using GameOver.ArchitectureTests.Fixtures.BuildingBlocks.Application;
using GameOver.ArchitectureTests.Fixtures.Shared.Contracts;
using GameOver.ArchitectureTests.Fixtures.Shop.Application;

namespace GameOver.ArchitectureTests.Fixtures.Shop.Api.Endpoints;

public sealed class CrossModuleContractsEndpoint
{
    public IBillingContract? Contract { get; set; }
}

public sealed class OwnModuleEndpoint
{
    public ShopService? Own { get; set; }

    public BuildingBlockService? BuildingBlock { get; set; }

    public SharedDto? Dto { get; set; }
}
