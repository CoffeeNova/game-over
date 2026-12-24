using System.ComponentModel;
using GameOver.Server.E2ETests.Stack;

namespace GameOver.Server.E2ETests.Checks;

public sealed class ProcessRunnerTests
{
    private const string PowerShell = "pwsh";

    [Test]
    public async Task Run_StopsProcess_WhenCancelled()
    {
        // Arrange
        await RequirePowerShell();
        var file = Path.Combine(Path.GetTempPath(), $"e2e-{Guid.NewGuid():N}");
        var script = $"Start-Sleep -Seconds 2; Set-Content -LiteralPath '{file}' -Value late";
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(1));

        // Act and Assert
        await Should.ThrowAsync<OperationCanceledException>(() => RunPowerShell(script, cancellation.Token));
        await Task.Delay(TimeSpan.FromSeconds(5));
        var isWritten = File.Exists(file);
        File.Delete(file);
        isWritten.ShouldBeFalse();
    }

    [Test]
    public async Task Run_ReportsNoArguments_WhenProcessFails()
    {
        // Arrange
        const string Argument = "no-such-command-secret";

        // Act and Assert
        var error = await Should.ThrowAsync<InvalidOperationException>(() =>
            ProcessRunner.Run("dotnet", [Argument], AppContext.BaseDirectory, CancellationToken.None)
        );
        error.Message.ShouldContain("dotnet");
        error.Message.ShouldContain("exited with 1");
        error.Message.ShouldNotContain(Argument);
    }

    // Windows ships only Windows PowerShell, and helper tests must pass on a machine with the SDK alone.
    private static async Task RequirePowerShell()
    {
        try
        {
            await RunPowerShell("exit 0", CancellationToken.None);
        }
        catch (Win32Exception)
        {
            Assert.Inconclusive($"PowerShell 7 ({PowerShell}) is not installed.");
        }
    }

    private static Task<string> RunPowerShell(string script, CancellationToken cancellationToken) =>
        ProcessRunner.Run(PowerShell, ["-NoProfile", "-Command", script], AppContext.BaseDirectory, cancellationToken);
}
