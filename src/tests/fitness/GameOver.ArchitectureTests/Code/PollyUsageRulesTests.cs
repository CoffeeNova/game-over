using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public sealed class PollyUsageRulesTests
{
    private const string ModuleFile = "server/modules/devices/GameOver.Devices.Infrastructure/Any.cs";

    [Test]
    public async Task PollyUsageViolations_ReturnsNone_WhenRealCodeIsScanned()
    {
        // Act
        var violations = await CodeRules.PollyUsageViolations(
            ProjectGraph.FindSourceRoot(),
            TestContext.CurrentContext.CancellationToken
        );

        // Assert
        violations.ShouldBeEmpty();
    }

    [TestCase("using Polly;")]
    [TestCase("using Polly.Retry;")]
    [TestCase("global using Polly;")]
    [TestCase("@using Polly")]
    [TestCase("using Breaker = Polly.CircuitBreaker.BrokenCircuitException;")]
    [TestCase("catch (global::Polly.Timeout.TimeoutRejectedException)")]
    public void PollyUsageViolations_ReportsFile_WhenPollyIsNamed(string code)
    {
        // Act
        var violations = Check(ModuleFile, code);

        // Assert
        violations.ShouldHaveSingleItem().Project.ShouldBe(ModuleFile);
    }

    [TestCase("server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Bootstrap/Any.cs")]
    [TestCase("server/building-blocks/GameOver.BuildingBlocks.Infrastructure/HttpOther/Any.cs")]
    [TestCase("windows/GameOver.Windows.Infrastructure/Server/Any.cs")]
    [TestCase("windows/GameOver.Windows.Service/Http/Any.cs")]
    [TestCase("tests/integration/GameOver.Host.IntegrationTests/Any.cs")]
    public void PollyUsageViolations_ReportsFile_WhenFolderIsNotAllowed(string path)
    {
        // Act
        var violations = Check(path, "using Polly;");

        // Assert
        violations.ShouldHaveSingleItem().Project.ShouldBe(path);
    }

    [TestCase("server/building-blocks/GameOver.BuildingBlocks.Infrastructure/Http/Any.cs")]
    [TestCase("windows/GameOver.Windows.Infrastructure/Http/Any.cs")]
    [TestCase("tests/unit/GameOver.BuildingBlocks.UnitTests/Http/Any.cs")]
    [TestCase("tests/integration/GameOver.Windows.IntegrationTests/Http/Any.cs")]
    public void PollyUsageViolations_ReturnsNone_WhenFolderIsAllowed(string path)
    {
        // Act
        var violations = Check(path, "using Polly;");

        // Assert
        violations.ShouldBeEmpty();
    }

    [TestCase("// Polly retries this.")]
    [TestCase("using PollyFoo;")]
    public void PollyUsageViolations_ReturnsNone_WhenPollyIsNotUsed(string code)
    {
        // Act
        var violations = Check(ModuleFile, code);

        // Assert
        violations.ShouldBeEmpty();
    }

    private static IReadOnlyList<Violation> Check(string path, string code) =>
        CodeRules.PollyUsageViolations([(path, code)]);
}
