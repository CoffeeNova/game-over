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

    [Test]
    public void Discover_SkipsBuildingBlocksAndShared_WhenFixturesAreScanned()
    {
        // Act
        var layers = ModuleLayers.Discover(FixtureArchitecture.Instance, FixtureArchitecture.Root);

        // Assert
        layers.Select(layer => layer.Module).Distinct().Order().ShouldBe(["Billing", "Shop"]);
    }
}
