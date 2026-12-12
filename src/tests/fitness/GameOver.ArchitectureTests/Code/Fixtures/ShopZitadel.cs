namespace GameOver.ArchitectureTests.Fixtures.Shop.Infrastructure.IdentityProvider.Zitadel
{
    public sealed class ShopZitadelClient;

    public sealed class ShopZitadelHelper
    {
        public ShopZitadelClient? Client { get; set; }
    }
}

namespace GameOver.ArchitectureTests.Fixtures.Shop.Infrastructure.Bootstrap
{
    public sealed class ShopZitadelBootstrap
    {
        public IdentityProvider.Zitadel.ShopZitadelClient? Client { get; set; }
    }
}

namespace GameOver.ArchitectureTests.Fixtures.Shop.Infrastructure.Accounts
{
    public sealed class ShopZitadelLeak
    {
        public IdentityProvider.Zitadel.ShopZitadelClient? Client { get; set; }
    }
}
