namespace GameOver.ArchitectureTests.Graph;

public sealed class PackageRulesTests
{
    // Every project kind that ForbiddenPackages constrains.
    private static readonly string[] _checkedKinds =
    [
        "BuildingBlock.Domain",
        "Module.Domain",
        "Module.Application",
        "Module.Contracts",
        "Windows.Domain",
        "Windows.Application",
        "Windows.Contracts",
        "Windows.Service",
        "Windows.Agent",
        "Shared.Policy",
    ];

    [Test]
    public void ForbiddenPackages_ReturnsNone_WhenRealGraphIsLoaded()
    {
        // Arrange
        var graph = RealGraph.Value;
        _checkedKinds.ShouldBeSubsetOf(graph.KindShapes, "The real graph lacks project kinds this rule checks.");

        // Act
        var violations = PackageRules.ForbiddenPackages(graph);

        // Assert
        violations.ShouldBeEmpty();
    }

    [TestCase("GameOver.BuildingBlocks.Domain", "Any.Package")]
    [TestCase("GameOver.Devices.Domain", "Microsoft.EntityFrameworkCore")]
    [TestCase("GameOver.Devices.Domain", "Npgsql.EntityFrameworkCore.PostgreSQL")]
    [TestCase("GameOver.Devices.Domain", "Mediator.Abstractions")]
    [TestCase("GameOver.Devices.Domain", "Ardalis.Specification")]
    [TestCase("GameOver.Devices.Domain", "Microsoft.AspNetCore.Http")]
    [TestCase("GameOver.Devices.Application", "Microsoft.EntityFrameworkCore.Relational")]
    [TestCase("GameOver.Devices.Application", "Microsoft.AspNetCore.Mvc.Core")]
    [TestCase("GameOver.Devices.Application", "Npgsql")]
    [TestCase("GameOver.Devices.Contracts", "Microsoft.EntityFrameworkCore")]
    [TestCase("GameOver.Devices.Contracts", "Any.Package")]
    [TestCase("GameOver.Windows.Domain", "Microsoft.Extensions.Http.Resilience")]
    [TestCase("GameOver.Windows.Application", "Microsoft.Extensions.Http.Resilience")]
    [TestCase("GameOver.Windows.Contracts", "Microsoft.Extensions.Http.Resilience")]
    [TestCase("GameOver.Windows.Service", "Microsoft.Extensions.Http.Resilience")]
    [TestCase("GameOver.Windows.Agent", "Microsoft.Extensions.Http.Resilience")]
    [TestCase("GameOver.Shared.Policy", "Any.Package")]
    [TestCase("GameOver.Shared.Policy", "NodaTime.Serialization.SystemTextJson")]
    public void ForbiddenPackages_ReportsViolation_WhenPackageIsPlanted(string project, string package)
    {
        // Arrange
        var graph = RealGraph.Value.WithPackage(project, package);

        // Act
        var violations = PackageRules.ForbiddenPackages(graph);

        // Assert
        var violation = violations.ShouldHaveSingleItem();
        violation.Project.ShouldBe(project);
        violation.Detail.ShouldContain(package);
    }

    [TestCase("GameOver.BuildingBlocks.Domain")]
    [TestCase("GameOver.Devices.Domain")]
    [TestCase("GameOver.Devices.Application")]
    [TestCase("GameOver.Devices.Contracts")]
    [TestCase("GameOver.Shared.Policy")]
    public void ForbiddenPackages_ReportsViolation_WhenAspNetCoreFrameworkIsPlanted(string project)
    {
        // Arrange
        var graph = RealGraph.Value.WithFrameworkReference(project, "Microsoft.AspNetCore.App");

        // Act
        var violations = PackageRules.ForbiddenPackages(graph);

        // Assert
        var violation = violations.ShouldHaveSingleItem();
        violation.Project.ShouldBe(project);
        violation.Detail.ShouldContain("Microsoft.AspNetCore.App");
    }

    [TestCase("Ardalis.Specification")]
    [TestCase("Mediator.Abstractions")]
    public void ForbiddenPackages_ReturnsNone_WhenApplicationUsesAllowedPackage(string package)
    {
        // Arrange
        var graph = RealGraph.Value.WithPackage("GameOver.Devices.Application", package);

        // Act
        var violations = PackageRules.ForbiddenPackages(graph);

        // Assert
        violations.ShouldBeEmpty();
    }

    [TestCase("GameOver.Devices.Infrastructure")]
    [TestCase("GameOver.Devices.Api")]
    public void ForbiddenPackages_ReturnsNone_WhenOuterLayerUsesAnyPackage(string project)
    {
        // Arrange
        var graph = RealGraph.Value.WithPackage(project, "Any.Package");

        // Act
        var violations = PackageRules.ForbiddenPackages(graph);

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void ForbiddenPackages_ReturnsNone_WhenWindowsInfrastructureUsesResiliencePackage()
    {
        // Arrange
        var graph = RealGraph.Value.WithPackage(
            "GameOver.Windows.Infrastructure",
            "Microsoft.Extensions.Http.Resilience"
        );

        // Act
        var violations = PackageRules.ForbiddenPackages(graph);

        // Assert
        violations.ShouldBeEmpty();
    }
}
