namespace GameOver.ArchitectureTests.Code;

public sealed class ModuleLayersTests
{
    [TestCase("GameOver.BuildingBlocks.Domain")]
    [TestCase("GameOver.Shared.Contracts")]
    [TestCase("GameOver.Host.Application")]
    [TestCase("GameOver.Web.Api")]
    [TestCase("GameOver.Windows.Domain")]
    public void ModuleOf_ReturnsNull_WhenNamespaceIsNotAModule(string namespaceFullName)
    {
        // Act
        var module = ModuleLayers.ModuleOf(namespaceFullName, "GameOver");

        // Assert
        module.ShouldBeNull();
    }

    [Test]
    public void ModuleOf_ReturnsModule_WhenNamespaceIsAModuleLayer()
    {
        // Act
        var module = ModuleLayers.ModuleOf("GameOver.Devices.Domain.Pairing", "GameOver");

        // Assert
        module.ShouldBe("Devices");
    }

    [TestCase("GameOver.Host.Infrastructure")]
    [TestCase("GameOver.Shared.Domain.Models")]
    [TestCase("GameOver.BuildingBlocks.Infrastructure.Persistence")]
    [TestCase("GameOver.Devices.Bootstrap")]
    public void LayerOf_ReturnsNull_WhenNamespaceIsNotAModuleLayer(string namespaceFullName)
    {
        // Act
        var layer = ModuleLayers.LayerOf(namespaceFullName, "GameOver");

        // Assert
        layer.ShouldBeNull();
    }

    [Test]
    public void LayerOf_ReturnsModuleAndLayer_WhenNamespaceIsAModuleLayer()
    {
        // Act
        var layer = ModuleLayers.LayerOf("GameOver.Devices.Infrastructure.Persistence", "GameOver");

        // Assert
        layer.ShouldBe(new ModuleLayer("Devices", "Infrastructure"));
    }

    [Test]
    public void Discover_SkipsBuildingBlocksAndShared_WhenFixturesAreScanned()
    {
        // Act
        var layers = ModuleLayers.Discover(FixtureArchitecture.Instance, FixtureArchitecture.Root);

        // Assert
        layers.Select(layer => layer.Module).Distinct().Order().ShouldBe(["Billing", "Shop"]);
    }
}
