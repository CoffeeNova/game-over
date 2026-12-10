namespace GameOver.ArchitectureTests.Code;

public sealed class ProviderAdapterRulesTests
{
    [Test]
    public void ProviderAdapterViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Arrange
        var architecture = ServerArchitecture.Instance;

        // Act
        var violations = CodeRules.ProviderAdapterViolations(architecture, "GameOver");

        // Assert
        architecture.Types.ShouldContain(type =>
            type.Namespace.FullName.Contains(".Zitadel", StringComparison.Ordinal)
        );
        violations.ShouldBeEmpty();
    }

    [Test]
    public void ProviderAdapterViolations_ReportsOnlyLeak_WhenFixturesAreScanned()
    {
        // Act
        var violations = CodeRules.ProviderAdapterViolations(FixtureArchitecture.Instance, FixtureArchitecture.Root);

        // Assert
        violations
            .Select(violation => violation.Project)
            .ShouldBe([$"{FixtureArchitecture.Root}.Shop.Infrastructure.Accounts.ShopZitadelLeak"]);
    }
}
