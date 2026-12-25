namespace GameOver.ArchitectureTests.Graph;

public sealed class ReferenceRulesTests
{
    // Every project kind whose outgoing references the allowlist in ReferenceRules.IsAllowed constrains.
    private static readonly string[] _allowlistKinds =
    [
        "Host",
        "BuildingBlock.Domain",
        "BuildingBlock.Application",
        "BuildingBlock.Infrastructure",
        "BuildingBlock.Api",
        "Module.Domain",
        "Module.Contracts",
        "Module.Application",
        "Module.Infrastructure",
        "Module.Api",
        "Shared.Contracts",
        "Shared.Policy",
        "Web.Panel",
        "Web.Host",
        "Windows.Domain",
        "Windows.Contracts",
        "Windows.Application",
        "Windows.Infrastructure",
        "Windows.Service",
        "Windows.Agent",
    ];

    private static readonly string[] _webKinds = ["Web.Panel", "Web.Host"];

    private static readonly string[] _portableWindowsKinds = ["Windows.Domain", "Windows.Application"];

    private const string NothingToCheck = "The real graph lacks project kinds this rule checks.";

    [Test]
    public void DisallowedReferences_ReturnsNone_WhenRealGraphIsLoaded()
    {
        // Arrange
        var graph = RealGraph.Value;
        _allowlistKinds.ShouldBeSubsetOf(graph.KindShapes, NothingToCheck);

        // Act
        var violations = ReferenceRules.DisallowedReferences(graph);

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void SharedReachingOutward_ReturnsNone_WhenRealGraphIsLoaded()
    {
        // Arrange
        var graph = RealGraph.Value;
        graph.KindShapes.ShouldContain(shape => shape.StartsWith("Shared.", StringComparison.Ordinal), NothingToCheck);

        // Act
        var violations = ReferenceRules.SharedReachingOutward(graph);

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void PlatformLayersReachingWindowsTargets_ReturnsNone_WhenRealGraphIsLoaded()
    {
        // Arrange
        var graph = RealGraph.Value;
        _portableWindowsKinds.ShouldBeSubsetOf(graph.KindShapes, NothingToCheck);

        // Act
        var violations = ReferenceRules.PlatformLayersReachingWindowsTargets(graph);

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
    [TestCase("GameOver.BuildingBlocks.Contracts", "GameOver.BuildingBlocks.Domain")]
    [TestCase("GameOver.BuildingBlocks.Application", "GameOver.Devices.Contracts")]
    [TestCase("GameOver.Shared.Policy", "GameOver.Windows.Contracts")]
    [TestCase("GameOver.Shared.Policy", "GameOver.Web.Panel")]
    [TestCase("GameOver.Shared.Policy", "GameOver.Devices.Domain")]
    [TestCase("GameOver.Devices.Contracts", "GameOver.Shared.Policy")]
    [TestCase("GameOver.Devices.Infrastructure", "GameOver.Shared.Policy")]
    [TestCase("GameOver.Devices.Api", "GameOver.Shared.Policy")]
    [TestCase("GameOver.Devices.Domain", "GameOver.Shared.Theming")]
    [TestCase("GameOver.Devices.Application", "GameOver.Shared.Theming")]
    [TestCase("GameOver.Shared.Policy", "GameOver.Shared.Contracts")]
    [TestCase("GameOver.Shared.Policy", "GameOver.Shared.Theming")]
    [TestCase("GameOver.Windows.Agent", "GameOver.Windows.Domain")]
    [TestCase("GameOver.Windows.Agent", "GameOver.Shared.Policy")]
    [TestCase("GameOver.Windows.Domain", "GameOver.Windows.Infrastructure")]
    [TestCase("GameOver.Devices.Application", "GameOver.BuildingBlocks.Infrastructure")]
    [TestCase("GameOver.Devices.Application", "GameOver.BuildingBlocks.Api")]
    [TestCase("GameOver.Windows.Contracts", "GameOver.Windows.Domain")]
    [TestCase("GameOver.Windows.Service", "GameOver.Windows.Domain")]
    [TestCase("GameOver.Windows.Service", "GameOver.Windows.Contracts")]
    [TestCase("GameOver.Windows.Application", "GameOver.Windows.Infrastructure")]
    [TestCase("GameOver.Windows.Application", "GameOver.BuildingBlocks.Domain")]
    [TestCase("GameOver.Windows.Infrastructure", "GameOver.Windows.Contracts")]
    [TestCase("GameOver.Host", "GameOver.Web.Panel")]
    [TestCase("GameOver.Host", "GameOver.Windows.Contracts")]
    [TestCase("GameOver.Web.Panel", "GameOver.Shared.Policy")]
    [TestCase("GameOver.Web.Panel", "GameOver.Host")]
    [TestCase("GameOver.Web.Panel", "GameOver.Devices.Contracts")]
    [TestCase("GameOver.Web.Panel", "GameOver.BuildingBlocks.Contracts")]
    [TestCase("GameOver.Web.Panel", "GameOver.Windows.Contracts")]
    [TestCase("GameOver.Web.Host", "GameOver.Shared.Policy")]
    [TestCase("GameOver.Web.Host", "GameOver.Host")]
    [TestCase("GameOver.Web.Host", "GameOver.Devices.Contracts")]
    [TestCase("GameOver.Web.Host", "GameOver.BuildingBlocks.Contracts")]
    [TestCase("GameOver.Web.Host", "GameOver.Windows.Contracts")]
    [TestCase("GameOver.Web.Panel", "GameOver.Web.Host")]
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

    [TestCase("GameOver.Windows.Service", "GameOver.Windows.Infrastructure")]
    [TestCase("GameOver.Windows.Infrastructure", "GameOver.Windows.Domain")]
    [TestCase("GameOver.Windows.Application", "GameOver.Shared.Policy")]
    [TestCase("GameOver.Host", "GameOver.Devices.Api")]
    [TestCase("GameOver.Devices.Domain", "GameOver.BuildingBlocks.Contracts")]
    [TestCase("GameOver.Devices.Domain", "GameOver.Shared.Policy")]
    [TestCase("GameOver.Devices.Application", "GameOver.Shared.Policy")]
    public void DisallowedReferences_ReturnsNone_WhenAllowedReferenceIsPlanted(string from, string to)
    {
        // Arrange
        var graph = RealGraph.Value.WithReference(from, to);

        // Act
        var violations = ReferenceRules.DisallowedReferences(graph);

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void DisallowedReferences_ReportsViolation_WhenReferencedProjectIsNotUnderSrc()
    {
        // Arrange
        var graph = RealGraph.Value.WithReference("GameOver.Devices.Domain", "GameOver.Nope");

        // Act
        var violations = ReferenceRules.DisallowedReferences(graph);

        // Assert
        var violation = violations.ShouldHaveSingleItem();
        violation.Project.ShouldBe("GameOver.Devices.Domain");
        violation.Detail.ShouldContain("GameOver.Nope");
        violation.Detail.ShouldContain("not a project under src/");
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
    public void WebReachingForbiddenProjects_ReturnsNone_WhenRealGraphIsLoaded()
    {
        // Arrange
        var graph = RealGraph.Value;
        _webKinds.ShouldBeSubsetOf(graph.KindShapes, NothingToCheck);

        // Act
        var violations = ReferenceRules.WebReachingForbiddenProjects(graph);

        // Assert
        violations.ShouldBeEmpty();
    }

    [TestCase("GameOver.Shared.Policy")]
    [TestCase("GameOver.Devices.Contracts")]
    public void WebReachingForbiddenProjects_ReportsPanelAndHost_WhenSharedContractsReferencesForbiddenProject(
        string forbidden
    )
    {
        // Arrange
        var graph = RealGraph.Value.WithReference("GameOver.Shared.Contracts", forbidden);

        // Act
        var violations = ReferenceRules.WebReachingForbiddenProjects(graph);

        // Assert
        violations
            .Select(violation => violation.Project)
            .ShouldBe(["GameOver.Web.Panel", "GameOver.Web.Host"], ignoreOrder: true);
        violations.ShouldAllBe(violation => violation.Detail.Contains(forbidden));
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
    public void PlatformLayersReachingWindowsTargets_ReportsApplication_WhenWindowsTargetIsReachedTransitively()
    {
        // Arrange
        var graph = RealGraph.Value.WithReference("GameOver.Windows.Contracts", "GameOver.Windows.Infrastructure");

        // Act
        var violations = ReferenceRules.PlatformLayersReachingWindowsTargets(graph);

        // Assert
        var violation = violations.Single(violation => violation.Project == "GameOver.Windows.Application");
        violation.Detail.ShouldContain("GameOver.Windows.Infrastructure");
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
