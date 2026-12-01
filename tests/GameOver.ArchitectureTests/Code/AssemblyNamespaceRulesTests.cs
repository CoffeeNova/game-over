namespace GameOver.ArchitectureTests.Code;

public sealed class AssemblyNamespaceRulesTests
{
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
