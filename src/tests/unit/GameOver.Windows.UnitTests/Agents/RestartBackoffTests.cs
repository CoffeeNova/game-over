using GameOver.Windows.Application.Agents;

namespace GameOver.Windows.UnitTests.Agents;

public class RestartBackoffTests
{
    private readonly RestartBackoff _backoff = new();

    [Test]
    public void Next_ReturnsGrowingDelays_WhenRunsAreShort()
    {
        // Act
        var delays = DelaysOf(0, 0, 0, 0, 0, 0);

        // Assert
        delays.ShouldBe([1, 2, 5, 10, 10, 10]);
    }

    [TestCase(59, 5)]
    [TestCase(60, 1)]
    public void Next_StartsAgainOnlyAfterStableRun_WhenRunTimeIsNearLimit(int runSeconds, int expectedSeconds)
    {
        // Act
        var delays = DelaysOf(0, 0, runSeconds);

        // Assert
        delays[^1].ShouldBe(expectedSeconds);
    }

    [Test]
    public void Next_ReturnsTwoSeconds_WhenShortRunFollowsStableRun()
    {
        // Act
        var delays = DelaysOf(0, 0, 60, 0);

        // Assert
        delays[^1].ShouldBe(2);
    }

    private List<double> DelaysOf(params int[] runSeconds)
    {
        List<double> delays = [];
        RestartDelay? last = null;
        foreach (var seconds in runSeconds)
        {
            last = _backoff.Next(last, TimeSpan.FromSeconds(seconds));
            delays.Add(last.Duration.TotalSeconds);
        }

        return delays;
    }
}
