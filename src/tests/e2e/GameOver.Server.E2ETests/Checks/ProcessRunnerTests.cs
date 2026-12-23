using GameOver.Server.E2ETests.Stack;

namespace GameOver.Server.E2ETests.Checks;

public sealed class ProcessRunnerTests
{
    [Test]
    public async Task Run_StopsProcess_WhenCancelled()
    {
        // Arrange
        var file = Path.Combine(Path.GetTempPath(), $"e2e-{Guid.NewGuid():N}");
        var script = $"Start-Sleep -Seconds 2; Set-Content -LiteralPath '{file}' -Value late";
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(1));

        // Act
        await Should.ThrowAsync<OperationCanceledException>(() =>
            ProcessRunner.Run("pwsh", ["-NoProfile", "-Command", script], AppContext.BaseDirectory, cancellation.Token)
        );

        // Assert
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

        // Act
        var error = await Should.ThrowAsync<InvalidOperationException>(() =>
            ProcessRunner.Run("dotnet", [Argument], AppContext.BaseDirectory, CancellationToken.None)
        );

        // Assert
        error.Message.ShouldContain("dotnet");
        error.Message.ShouldContain("exited with 1");
        error.Message.ShouldNotContain(Argument);
    }
}
