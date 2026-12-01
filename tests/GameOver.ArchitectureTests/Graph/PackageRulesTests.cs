namespace GameOver.ArchitectureTests.Graph;

public sealed class PackageRulesTests
{
    [Test]
    public void ForbiddenPackages_ReturnsNone_WhenRealGraphIsLoaded()
    {
        // Act
        var violations = PackageRules.ForbiddenPackages(RealGraph.Value);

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
}
