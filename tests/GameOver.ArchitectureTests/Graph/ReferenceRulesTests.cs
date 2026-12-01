namespace GameOver.ArchitectureTests.Graph;

public sealed class ReferenceRulesTests
{
    [Test]
    public void DisallowedReferences_ReturnsNone_WhenRealGraphIsLoaded()
    {
        // Act
        var violations = ReferenceRules.DisallowedReferences(RealGraph.Value);

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void SharedReachingOutward_ReturnsNone_WhenRealGraphIsLoaded()
    {
        // Act
        var violations = ReferenceRules.SharedReachingOutward(RealGraph.Value);

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void PlatformLayersReachingWindowsTargets_ReturnsNone_WhenRealGraphIsLoaded()
    {
        // Act
        var violations = ReferenceRules.PlatformLayersReachingWindowsTargets(RealGraph.Value);

        // Assert
        violations.ShouldBeEmpty();
    }

    [TestCase("GameOver.Devices.Domain", "GameOver.Devices.Infrastructure")]
    [TestCase("GameOver.Devices.Application", "GameOver.Families.Domain")]
    [TestCase("GameOver.Devices.Application", "GameOver.Families.Infrastructure")]
    [TestCase("GameOver.Devices.Application", "GameOver.Families.Api")]
    [TestCase("GameOver.Devices.Application", "GameOver.Families.Application")]
    [TestCase("GameOver.Devices.Contracts", "GameOver.BuildingBlocks.Domain")]
    [TestCase("GameOver.Devices.Api", "GameOver.BuildingBlocks.Infrastructure")]
    [TestCase("GameOver.BuildingBlocks.Domain", "GameOver.BuildingBlocks.Application")]
    [TestCase("GameOver.BuildingBlocks.Application", "GameOver.Devices.Contracts")]
    [TestCase("GameOver.Shared.Policy", "GameOver.Windows.Contracts")]
    [TestCase("GameOver.Shared.Policy", "GameOver.Web.Panel")]
    [TestCase("GameOver.Shared.Policy", "GameOver.Devices.Domain")]
    [TestCase("GameOver.Windows.Agent", "GameOver.Windows.Domain")]
    [TestCase("GameOver.Windows.Agent", "GameOver.Shared.Policy")]
    [TestCase("GameOver.Windows.Domain", "GameOver.Windows.Infrastructure")]
    public void DisallowedReferences_ReportsViolation_WhenReferenceIsPlanted(string from, string to)
    {
        // Arrange
        var graph = RealGraph.Value.WithReference(from, to);

        // Act
        var violations = ReferenceRules.DisallowedReferences(graph);

        // Assert
        var violation = violations.ShouldHaveSingleItem();
        violation.Project.ShouldBe(from);
        violation.Detail.ShouldContain(to);
    }

    [Test]
    public void DisallowedReferences_ReturnsNone_WhenApplicationReferencesAnotherModulesContracts()
    {
        // Arrange
        var graph = RealGraph.Value.WithReference("GameOver.Devices.Application", "GameOver.Families.Contracts");

        // Act
        var violations = ReferenceRules.DisallowedReferences(graph);

        // Assert
        violations.ShouldBeEmpty();
    }

    [TestCase("GameOver.Shared.Policy", "GameOver.Windows.Contracts")]
    [TestCase("GameOver.Shared.Policy", "GameOver.Web.Panel")]
    [TestCase("GameOver.Shared.Policy", "GameOver.Devices.Domain")]
    public void SharedReachingOutward_ReportsViolation_WhenSharedReferencesOutsideShared(string from, string to)
    {
        // Arrange
        var graph = RealGraph.Value.WithReference(from, to);

        // Act
        var violations = ReferenceRules.SharedReachingOutward(graph);

        // Assert
        var violation = violations.ShouldHaveSingleItem();
        violation.Project.ShouldBe(from);
        violation.Detail.ShouldContain(to);
    }

    [Test]
    public void SharedReachingOutward_ReportsSharedProject_WhenOutsideProjectIsReachedThroughAnotherSharedProject()
    {
        // Arrange
        var graph = RealGraph
            .Value.WithReference("GameOver.Shared.Policy", "GameOver.Shared.Theming")
            .WithReference("GameOver.Shared.Theming", "GameOver.Windows.Contracts");

        // Act
        var violations = ReferenceRules.SharedReachingOutward(graph);

        // Assert
        violations.Select(violation => violation.Project).ShouldContain("GameOver.Shared.Policy");
    }

    [Test]
    public void PlatformLayersReachingWindowsTargets_ReportsApplication_WhenReferencedProjectTargetsWindows()
    {
        // Arrange
        var graph = RealGraph.Value.WithTargetFramework("GameOver.Windows.Contracts", "net11.0-windows");

        // Act
        var violations = ReferenceRules.PlatformLayersReachingWindowsTargets(graph);

        // Assert
        var violation = violations.Single(violation => violation.Project == "GameOver.Windows.Application");
        violation.Detail.ShouldContain("GameOver.Windows.Contracts");
    }

    [Test]
    public void PlatformLayersReachingWindowsTargets_ReportsDomain_WhenItTargetsWindowsItself()
    {
        // Arrange
        var graph = RealGraph.Value.WithTargetFramework("GameOver.Windows.Domain", "net11.0-windows");

        // Act
        var violations = ReferenceRules.PlatformLayersReachingWindowsTargets(graph);

        // Assert
        violations.Select(violation => violation.Project).ShouldContain("GameOver.Windows.Domain");
    }
}
