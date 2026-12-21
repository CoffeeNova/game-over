using System.Diagnostics;
using GameOver.Windows.Infrastructure.Security;
using GameOver.Windows.IntegrationTests.Support;

namespace GameOver.Windows.IntegrationTests.Security;

[Category("Elevated")]
public class TokenPrivilegesTests
{
    [SetUp]
    public void RequireElevation() => Elevation.Require();

    [Test]
    public void Enable_RestoresPreviousState_WhenScopesAreNested()
    {
        // Arrange
        var outer = TokenPrivileges.Enable(TokenPrivileges.Restore);
        var inner = TokenPrivileges.Enable(TokenPrivileges.Restore);

        // Act
        inner.Dispose();
        var afterInner = RestoreState();
        outer.Dispose();
        var afterOuter = RestoreState();

        // Assert
        afterInner.ShouldBe("Enabled");
        afterOuter.ShouldBe("Disabled");
    }

    // A child process starts with the current privilege state of this process.
    private static string RestoreState()
    {
        using var process = Process.Start(
            new ProcessStartInfo("whoami", "/priv") { RedirectStandardOutput = true, UseShellExecute = false }
        )!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        var line = output.Split('\n').Single(text => text.StartsWith("SeRestorePrivilege", StringComparison.Ordinal));
        return line.TrimEnd().Split(' ', StringSplitOptions.RemoveEmptyEntries).Last();
    }
}
