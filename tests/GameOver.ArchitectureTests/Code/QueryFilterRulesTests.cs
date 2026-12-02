using ArchUnitNET.Loader;

namespace GameOver.ArchitectureTests.Code;

public sealed class QueryFilterRulesTests
{
    private const string Root = FixtureArchitecture.QueryFilterRoot;

    private static readonly string[] _brokenFixtures =
    [
        $"{Root}.Specs.IgnoringSpecification",
        $"{Root}.Specs.IgnoringQueryService",
        $"{Root}.Specs.NamedIgnoringQueryService",
        $"{Root}.Specs.AsyncIgnoringQueryService",
        $"{Root}.Specs.LambdaIgnoringQueryService",
        $"{Root}.Specs.NestedIgnoringHolder",
        "GameOver.ArchitectureTests.OutsideRootFixtures.OutsideRootIgnoringService",
        "GlobalNamespaceIgnoringService",
    ];

    [Test]
    public void IgnoreQueryFiltersViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Act
        var violations = CodeRules.IgnoreQueryFiltersViolations(ServerArchitecture.Instance);

        // Assert
        violations.ShouldBeEmpty();
    }

    [TestCaseSource(nameof(_brokenFixtures))]
    public void IgnoreQueryFiltersViolations_ReportsType_WhenFixtureCallsIgnoreQueryFilters(string fixtureType)
    {
        // Act
        var violations = CodeRules.IgnoreQueryFiltersViolations(FixtureArchitecture.Instance);

        // Assert
        violations.Select(violation => violation.Project).ShouldContain(fixtureType);
    }

    [Test]
    public void IgnoreQueryFiltersViolations_Throws_WhenArchitectureHasNoTypes()
    {
        // Arrange
        var empty = new ArchLoader().Build();

        // Act
        var act = () => CodeRules.IgnoreQueryFiltersViolations(empty);

        // Assert
        act.ShouldThrow<InvalidOperationException>();
    }

    [Test]
    public void IgnoreQueryFiltersViolations_ReportsOnlyBrokenFixtures_WhenFixturesAreScanned()
    {
        // Act
        var violations = CodeRules.IgnoreQueryFiltersViolations(FixtureArchitecture.Instance);

        // Assert
        violations.Select(violation => violation.Project).Distinct().Order().ShouldBe(_brokenFixtures.Order());
    }
}
