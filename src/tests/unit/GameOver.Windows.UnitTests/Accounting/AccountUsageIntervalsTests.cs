using GameOver.Windows.Application.Accounting;
using GameOver.Windows.Domain.Accounting;
using static GameOver.Windows.UnitTests.Sessions.TestSessions;

namespace GameOver.Windows.UnitTests.Accounting;

public class AccountUsageIntervalsTests
{
    [Test]
    public void IsSatisfiedBy_ReturnsTrue_WhenIntervalBelongsToAccount()
    {
        // Act
        var satisfied = new AccountUsageIntervals(SidA).IsSatisfiedBy(Interval(SidA));

        // Assert
        satisfied.ShouldBeTrue();
    }

    [Test]
    public void IsSatisfiedBy_ReturnsFalse_WhenIntervalBelongsToAnotherAccount()
    {
        // Act
        var satisfied = new AccountUsageIntervals(SidA).IsSatisfiedBy(Interval(SidB));

        // Assert
        satisfied.ShouldBeFalse();
    }

    private static UsageInterval Interval(string sid) =>
        new(sid, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), TimeSpan.FromSeconds(5));
}
