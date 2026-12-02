using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public sealed class ServerArchitectureTests
{
    [Test]
    public void Instance_ContainsEveryServerProject_WhenGraphIsLoaded()
    {
        // Arrange
        var expected = RealGraph
            .Value.Projects.Values.Where(project =>
                project.Kind is HostKind or BuildingBlockKind or ModuleLayerKind or SharedKind { Name: "Contracts" }
            )
            .Select(project => project.Name);

        // Act
        var loaded = ServerArchitecture.Instance.Assemblies.Select(assembly => assembly.Name.Split(',')[0]).ToList();

        // Assert
        expected.ShouldBeSubsetOf(loaded);
    }

    [Test]
    public void Instance_ContainsTypesOfEveryRuleSubject_WhenRealCodeIsLoaded()
    {
        // Act
        var types = ServerArchitecture.Instance.Types.ToList();

        // Assert
        types.ShouldContain(type => type.FullName == "GameOver.Devices.Application.Diagnostics.Ping.PingHandler");
        types.ShouldContain(type =>
            type.FullName == "GameOver.BuildingBlocks.Infrastructure.Persistence.RestrictedSpecificationEvaluator"
        );
        types.ShouldContain(type => type.FullName == "GameOver.Devices.Api.Bootstrap.DevicesModuleBootstrap");
        types.ShouldContain(type => type.Assembly.Name.StartsWith("GameOver.Host", StringComparison.Ordinal));
    }

    [Test]
    public void DiscoverModuleLayers_FindsApiAndApplicationOfEveryModule_WhenRealCodeIsScanned()
    {
        // Arrange
        var expected = RealGraph
            .Value.Projects.Values.Select(project => project.Kind)
            .OfType<ModuleLayerKind>()
            .Where(kind => kind.Layer is "Api" or "Application")
            .Select(kind => (kind.Module, kind.Layer));

        // Act
        var found = ModuleLayers
            .Discover(ServerArchitecture.Instance, "GameOver")
            .Select(pair => (pair.Module, pair.Layer));

        // Assert
        expected.ShouldBeSubsetOf(found);
    }

    [Test]
    public void DiscoverModuleLayers_Throws_WhenRootHasNoModules()
    {
        // Act
        var act = () => ModuleLayers.Discover(ServerArchitecture.Instance, "No.Such.Root");

        // Assert
        act.ShouldThrow<InvalidOperationException>();
    }
}
