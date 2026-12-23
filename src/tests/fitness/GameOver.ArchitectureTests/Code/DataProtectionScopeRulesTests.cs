using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public sealed class DataProtectionScopeRulesTests
{
    [Test]
    public async Task LocalMachineScopeViolations_ReturnsNone_WhenRealWindowsCodeIsScanned()
    {
        // Act
        var violations = await CodeRules.LocalMachineScopeViolations(
            ProjectGraph.FindSourceRoot(),
            TestContext.CurrentContext.CancellationToken
        );

        // Assert
        violations.ShouldBeEmpty();
    }

    [Test]
    public void LocalMachineScopeViolations_ReportsOnlyBrokenFiles_WhenFixtureSourcesAreScanned()
    {
        // Arrange
        (string Path, string Text)[] files =
        [
            ("windows/A/Machine.cs", "ProtectedData.Protect(secret, null, DataProtectionScope.LocalMachine);"),
            ("windows/A/Spaced.cs", "var scope = DataProtectionScope . LocalMachine;"),
            ("windows/A/Cast.cs", "var scope = (DataProtectionScope)1;"),
            ("windows/A/User.cs", "ProtectedData.Protect(secret, null, DataProtectionScope.CurrentUser);"),
            ("windows/A/Comment.cs", "// DataProtectionScope.LocalMachine would let every user decrypt the blob."),
            ("windows/A/UsingStatic.cs", "using static System.Security.Cryptography.DataProtectionScope;"),
            ("windows/A/Alias.cs", "using Scope = System.Security.Cryptography.DataProtectionScope;"),
        ];

        // Act
        var violations = CodeRules.LocalMachineScopeViolations(files);

        // Assert
        violations
            .Select(violation => violation.Project)
            .Order(StringComparer.Ordinal)
            .ShouldBe([
                "windows/A/Alias.cs",
                "windows/A/Cast.cs",
                "windows/A/Machine.cs",
                "windows/A/Spaced.cs",
                "windows/A/UsingStatic.cs",
            ]);
    }
}
