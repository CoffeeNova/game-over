using GameOver.Windows.Infrastructure.Accounting;

namespace GameOver.Windows.IntegrationTests.Accounting;

public class WindowsUnbiasedClockTests
{
    [Test]
    public async Task Elapsed_Advances_WhenTimePasses()
    {
        // Arrange
        var clock = new WindowsUnbiasedClock();
        var first = clock.Elapsed;

        // Act
        await Task.Delay(100, TestContext.CurrentContext.CancellationToken);
        var second = clock.Elapsed;

        // Assert
        second.ShouldBeGreaterThan(first);
        (second - first).ShouldBeLessThan(TimeSpan.FromMinutes(1));
    }
}
