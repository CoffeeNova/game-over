namespace GameOver.ArchitectureTests.Code;

public sealed class LayerRulesTests
{
    private const string Fixtures = FixtureArchitecture.Root;

    private static readonly string[] _brokenLayerFixtures =
    [
        $"{Fixtures}.Shop.Domain.EfDomain",
        $"{Fixtures}.Shop.Domain.AspNetDomain",
        $"{Fixtures}.Shop.Domain.SpecificationDomain",
        $"{Fixtures}.Shop.Domain.MediatorDomain",
        $"{Fixtures}.Shop.Domain.CrossModuleDomain",
        $"{Fixtures}.Shop.Domain.ContractsDomain",
        $"{Fixtures}.Shop.Application.NpgsqlApplication",
        $"{Fixtures}.Shop.Application.EfApplication",
        $"{Fixtures}.Shop.Application.AspNetApplication",
        $"{Fixtures}.Shop.Application.CrossDomainApplication",
        $"{Fixtures}.Shop.Application.CrossApplicationApplication",
        $"{Fixtures}.Shop.Application.CrossInfrastructureApplication",
        $"{Fixtures}.Shop.Application.CrossApiApplication",
    ];

    [Test]
    public void LayerDependencyViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Act
        var violations = CodeRules.LayerDependencyViolations(ServerArchitecture.Instance, "GameOver");

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void ApiInfrastructureViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Act
        var violations = CodeRules.ApiInfrastructureViolations(ServerArchitecture.Instance, "GameOver");

        // Assert
        violations.ShouldBeEmpty();
    }

    [TestCaseSource(nameof(_brokenLayerFixtures))]
    public void LayerDependencyViolations_ReportsType_WhenFixtureBreaksRule(string fixtureType)
    {
        // Act
        var violations = CodeRules.LayerDependencyViolations(FixtureArchitecture.Instance, Fixtures);

        // Assert
        violations.Select(violation => violation.Project).ShouldContain(fixtureType);
    }

    [Test]
    public void LayerDependencyViolations_ReportsOnlyBrokenFixtures_WhenFixturesAreScanned()
    {
        // Act
        var violations = CodeRules.LayerDependencyViolations(FixtureArchitecture.Instance, Fixtures);

        // Assert
        violations.Select(violation => violation.Project).Order().ShouldBe(_brokenLayerFixtures.Order());
    }

    [Test]
    public void ApiInfrastructureViolations_ReportsOnlyEndpointsOutsideBootstrap_WhenFixturesAreScanned()
    {
        // Act
        var violations = CodeRules.ApiInfrastructureViolations(FixtureArchitecture.Instance, Fixtures);

        // Assert
        violations
            .Select(violation => violation.Project)
            .Order()
            .ShouldBe([
                $"{Fixtures}.Shop.Api.Endpoints.BadEndpoint",
                $"{Fixtures}.Shop.Api.Endpoints.BuildingBlockEndpoint",
            ]);
    }
}
