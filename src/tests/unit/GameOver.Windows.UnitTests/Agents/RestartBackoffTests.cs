using GameOver.Windows.Application.Agents;

namespace GameOver.Windows.UnitTests.Agents;

public class RestartBackoffTests
{
    private RestartBackoff _backoff = null!;

    [SetUp]
    public void SetUp() => _backoff = new RestartBackoff();

    [Test]
    public void Next_ReturnsGrowingDelays_WhenRunsAreShort()
    {
        // Act
        var delays = Enumerable.Range(0, 6).Select(_ => _backoff.Next(TimeSpan.Zero).TotalSeconds).ToList();

        // Assert
        delays.ShouldBe([1, 2, 5, 10, 10, 10]);
    }

    [TestCase(59, 5)]
    [TestCase(60, 1)]
    public void Next_StartsAgainOnlyAfterStableRun_WhenRunTimeIsNearLimit(int runSeconds, int expectedSeconds)
    {
        // Arrange
        _backoff.Next(TimeSpan.Zero);
        _backoff.Next(TimeSpan.Zero);

        // Act
        var delay = _backoff.Next(TimeSpan.FromSeconds(runSeconds));

        // Assert
        delay.ShouldBe(TimeSpan.FromSeconds(expectedSeconds));
    }

    [Test]
    public void Next_ReturnsTwoSeconds_WhenShortRunFollowsStableRun()
    {
        // Arrange
        _backoff.Next(TimeSpan.Zero);
        _backoff.Next(TimeSpan.Zero);
        _backoff.Next(TimeSpan.FromSeconds(60));

        // Act
        var delay = _backoff.Next(TimeSpan.Zero);

        // Assert
        delay.ShouldBe(TimeSpan.FromSeconds(2));
    }
}
