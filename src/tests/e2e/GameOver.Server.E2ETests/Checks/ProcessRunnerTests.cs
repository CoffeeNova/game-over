using GameOver.Server.E2ETests.Stack;

namespace GameOver.Server.E2ETests.Checks;

public sealed class ProcessRunnerTests
{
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
