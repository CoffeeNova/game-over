namespace GameOver.ArchitectureTests.Code;

public sealed class OutboundHttpRulesTests
{
    [Test]
    public void OutboundHttpViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Arrange
        var architecture = ServerArchitecture.Instance;

        // Act
        var violations = CodeRules.OutboundHttpViolations(architecture, "GameOver");

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void OutboundHttpViolations_ReportsOnlyLeak_WhenFixturesAreScanned()
    {
        // Act
        var violations = CodeRules.OutboundHttpViolations(FixtureArchitecture.Instance, FixtureArchitecture.Root);

        // Assert
        violations
            .Select(violation => violation.Project)
            .Order(StringComparer.Ordinal)
            .ShouldBe([
                $"{FixtureArchitecture.Root}.Shop.Infrastructure.Payments.ShopHttpClientLeak",
                $"{FixtureArchitecture.Root}.Shop.Infrastructure.Payments.ShopHttpLeak",
            ]);
    }
}
