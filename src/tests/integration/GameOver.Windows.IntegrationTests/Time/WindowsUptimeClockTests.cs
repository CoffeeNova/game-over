using GameOver.Windows.Infrastructure.Time;

namespace GameOver.Windows.IntegrationTests.Time;

public class WindowsUptimeClockTests
{
    [Test]
    public async Task Elapsed_Advances_WhenTimePasses()
    {
        // Arrange
        var clock = new WindowsUptimeClock();
        var first = clock.Elapsed;

        // Act
        await Task.Delay(100, TestContext.CurrentContext.CancellationToken);
        var second = clock.Elapsed;

        // Assert
        second.ShouldBeGreaterThan(first);
        (second - first).ShouldBeLessThan(TimeSpan.FromMinutes(1));
    }

    [Test]
    public void Elapsed_IsNotBehindUnbiasedClock_WhenRead()
    {
        // Arrange
        var unbiased = new WindowsUnbiasedClock().Elapsed;

        // Act
        var uptime = new WindowsUptimeClock().Elapsed;

        // Assert
        uptime.ShouldBeGreaterThan(unbiased - TimeSpan.FromSeconds(1));
    }
}
