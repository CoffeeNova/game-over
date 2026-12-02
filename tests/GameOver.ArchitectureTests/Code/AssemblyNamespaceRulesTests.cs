using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public sealed class AssemblyNamespaceRulesTests
{
    private static readonly string[] _outsideFixtures =
    [
        "GameOver.ArchitectureFixtures.SiblingNamespace",
        "GameOver.ArchitectureTestsExtras.SharedPrefixNamespace",
        "Contoso.Fixtures.ForeignRootNamespace",
        "GlobalNamespaceIgnoringService",
    ];

    // The test assembly also holds generated types in other namespaces, so the tests check single fixtures, not the
    // whole violation list.
    private static IReadOnlyList<Violation> FixtureViolations() =>
        CodeRules.AssemblyNamespaceViolations(FixtureArchitecture.Instance, name =>
            name == FixtureArchitecture.AssemblyName
        );

    [TestCaseSource(nameof(_outsideFixtures))]
    public void AssemblyNamespaceViolations_ReportsType_WhenFixtureIsOutsideAssemblyNamespace(string fixtureType)
    {
        // Act
        var violations = FixtureViolations();

        // Assert
        violations.Select(violation => violation.Project).ShouldContain(fixtureType);
    }

    [Test]
    public void AssemblyNamespaceViolations_DoesNotReportType_WhenFixtureIsInsideAssemblyNamespace()
    {
        // Act
        var violations = FixtureViolations();

        // Assert
        violations
            .Select(violation => violation.Project)
            .ShouldNotContain("GameOver.ArchitectureTests.AssemblyNamespaceFixtures.InsideAssemblyNamespace");
    }

    [Test]
    public void AssemblyNamespaceViolations_Throws_WhenNoAssemblyMatchesThePredicate()
    {
        // Act
        var act = () => CodeRules.AssemblyNamespaceViolations(FixtureArchitecture.Instance, _ => false);

        // Assert
        act.ShouldThrow<InvalidOperationException>();
    }

    [Test]
    public void AssemblyNamespaceViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Act
        var violations = CodeRules.AssemblyNamespaceViolations(ServerArchitecture.Instance, "GameOver");

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void AssemblyNamespaceViolations_Throws_WhenNoAssemblyFitsTheRoot()
    {
        // Act
        var act = () => CodeRules.AssemblyNamespaceViolations(ServerArchitecture.Instance, "No.Such.Root");

        // Assert
        act.ShouldThrow<InvalidOperationException>();
    }

    [TestCase("GameOver.Devices.Domain", "GameOver.Devices.Domain", true)]
    [TestCase("GameOver.Devices.Domain", "GameOver.Devices.Domain.Pairing", true)]
    [TestCase("GameOver.Devices.Domain", "GameOver.Devices.Entities", false)]
    [TestCase("GameOver.Devices.Domain", "GameOver.Devices.DomainExtras", false)]
    [TestCase("GameOver.Devices.Domain", "Microsoft.Extensions.DependencyInjection", false)]
    [TestCase("GameOver.Devices.Domain", "", false)]
    public void IsInsideAssemblyNamespace_ReturnsExpected_WhenNamespaceIsCompared(
        string assemblyName,
        string namespaceFullName,
        bool expected
    )
    {
        // Act
        var inside = CodeRules.IsInsideAssemblyNamespace(assemblyName, namespaceFullName);

        // Assert
        inside.ShouldBe(expected);
    }
}
