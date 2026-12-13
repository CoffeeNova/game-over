using ArchUnitNET.Loader;

namespace GameOver.ArchitectureTests.Code;

public sealed class QueryFilterRulesTests
{
    private const string Root = FixtureArchitecture.QueryFilterRoot;

    private const string OptOutRoot = "GameOver.ArchitectureTests.OptOutFixtures";

    private static readonly string[] _brokenFixtures =
    [
        $"{Root}.Specs.IgnoringSpecification",
        $"{Root}.Specs.IgnoringQueryService",
        $"{Root}.Specs.NamedIgnoringQueryService",
        $"{Root}.Specs.AsyncIgnoringQueryService",
        $"{Root}.Specs.LambdaIgnoringQueryService",
        $"{Root}.Specs.NestedIgnoringHolder",
        $"{Root}.Specs.FamilyScope",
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

    private const string RealFamilyScope = "GameOver.BuildingBlocks.Infrastructure.Persistence.FamilyScope";

    [TestCase(RealFamilyScope, "AcrossFamilies(Microsoft.EntityFrameworkCore.DbSet`1<T>)", true)]
    [TestCase(RealFamilyScope, "AcrossFamilies<T>(Microsoft.EntityFrameworkCore.DbSet`1<T>)", true)]
    [TestCase(RealFamilyScope + "+<>c", "<AcrossFamilies>b__0_0(T)", true)]
    [TestCase(RealFamilyScope, "xAcrossFamiliesx(Microsoft.EntityFrameworkCore.DbSet`1<T>)", false)]
    [TestCase(RealFamilyScope, "AcrossFamiliesTwo(Microsoft.EntityFrameworkCore.DbSet`1<T>)", false)]
    [TestCase(RealFamilyScope, "TryAcrossFamilies(Microsoft.EntityFrameworkCore.DbSet`1<T>)", false)]
    [TestCase(RealFamilyScope, "FilterName", false)]
    [TestCase(RealFamilyScope + "Other", "AcrossFamilies(Microsoft.EntityFrameworkCore.DbSet`1<T>)", false)]
    [TestCase($"{Root}.Specs.FamilyScope", "AcrossFamilies(Microsoft.EntityFrameworkCore.DbSet`1<T>)", false)]
    public void IsFamilyScopeOptOutMember_MatchesExactName_WhenTypeAndMemberAreGiven(
        string typeFullName,
        string memberName,
        bool expected
    )
    {
        // Act
        var result = CodeRules.IsFamilyScopeOptOutMember(typeFullName, memberName);

        // Assert
        result.ShouldBe(expected);
    }

    [Test]
    public void FamilyScopeOptOutViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Act
        var violations = CodeRules.FamilyScopeOptOutViolations(ServerArchitecture.Instance, "GameOver");

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void FamilyScopeOptOutViolations_ReportsOnlyCallersOutsideInfrastructure_WhenFixturesAreScanned()
    {
        // Act
        var violations = CodeRules.FamilyScopeOptOutViolations(FixtureArchitecture.Instance, OptOutRoot);

        // Assert
        violations
            .Select(violation => violation.Project)
            .Distinct()
            .Order()
            .ShouldBe([
                $"{OptOutRoot}.Families.Api.ApiOptOutCaller",
                $"{OptOutRoot}.Families.Application.ApplicationOptOutCaller",
                $"{OptOutRoot}.Host.HostOptOutCaller",
                $"{OptOutRoot}.Host.Infrastructure.HostInfrastructureOptOutCaller",
            ]);
    }

    private const string DbContextRoot = "GameOver.ArchitectureTests.DbContextFixtures";

    [Test]
    public void DbContextBaseViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Act
        var violations = CodeRules.DbContextBaseViolations(ServerArchitecture.Instance);

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void DbContextBaseViolations_ReportsOnlyPlainContexts_WhenFixturesAreScanned()
    {
        // Act
        var violations = CodeRules.DbContextBaseViolations(FixtureArchitecture.Instance);

        // Assert
        violations
            .Select(violation => violation.Project)
            .Order()
            .ShouldBe([
                $"{DbContextRoot}.Contexts.DerivedFromMiddleDbContext",
                $"{DbContextRoot}.Contexts.MiddleDbContext",
                $"{DbContextRoot}.Contexts.PlainDbContext",
            ]);
    }

    [Test]
    public void DbContextBaseViolations_Throws_WhenArchitectureHasNoTypes()
    {
        // Arrange
        var empty = new ArchLoader().Build();

        // Act
        var act = () => CodeRules.DbContextBaseViolations(empty);

        // Assert
        act.ShouldThrow<InvalidOperationException>();
    }

    [Test]
    public void DbContextRegistrationViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Act
        var violations = CodeRules.DbContextRegistrationViolations(ServerArchitecture.Instance, "GameOver");

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void DbContextRegistrationViolations_ReportsOnlyCallersOutsideBuildingBlocks_WhenFixturesAreScanned()
    {
        // Act
        var violations = CodeRules.DbContextRegistrationViolations(FixtureArchitecture.Instance, DbContextRoot);

        // Assert
        violations
            .Select(violation => violation.Project)
            .Distinct()
            .Order()
            .ShouldBe([
                $"{DbContextRoot}.Registrations.AddDbContextCaller",
                $"{DbContextRoot}.Registrations.AddDbContextFactoryCaller",
                $"{DbContextRoot}.Registrations.AddDbContextPoolCaller",
            ]);
    }

    [Test]
    public void DbContextRegistrationViolations_Throws_WhenArchitectureHasNoTypes()
    {
        // Arrange
        var empty = new ArchLoader().Build();

        // Act
        var act = () => CodeRules.DbContextRegistrationViolations(empty, "GameOver");

        // Assert
        act.ShouldThrow<InvalidOperationException>();
    }

    [Test]
    public void FamilyScopeOptOutViolations_Throws_WhenArchitectureHasNoTypes()
    {
        // Arrange
        var empty = new ArchLoader().Build();

        // Act
        var act = () => CodeRules.FamilyScopeOptOutViolations(empty, "GameOver");

        // Assert
        act.ShouldThrow<InvalidOperationException>();
    }
}
