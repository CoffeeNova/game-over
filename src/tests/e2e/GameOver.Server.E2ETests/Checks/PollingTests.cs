using GameOver.Server.E2ETests.Stack;

namespace GameOver.Server.E2ETests.Checks;

public sealed class PollingTests
{
    [Test]
    public async Task Until_ReturnsTrue_WhenLaterCheckPasses()
    {
        // Arrange
        var checks = 0;

        // Act
        var isPassed = await Polling.Until(
            _ => Task.FromResult(++checks == 3),
            TimeSpan.FromMinutes(1),
            TimeSpan.FromMilliseconds(1),
            CancellationToken.None
        );

        // Assert
        isPassed.ShouldBeTrue();
        checks.ShouldBe(3);
    }

    [Test]
    public async Task Until_ReturnsFalse_WhenTimeoutPassed()
    {
        // Arrange
        var checks = 0;

        // Act
        var isPassed = await Polling.Until(
            _ => Task.FromResult(++checks < 0),
            TimeSpan.Zero,
            TimeSpan.FromMilliseconds(1),
            CancellationToken.None
        );

        // Assert
        isPassed.ShouldBeFalse();
        checks.ShouldBe(1);
    }
}
