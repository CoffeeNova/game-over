using GameOver.Windows.Domain.Accounting;
using static GameOver.Windows.UnitTests.Sessions.TestSessions;

namespace GameOver.Windows.UnitTests.Accounting;

public class UsageIntervalTests
{
    private static readonly DateTimeOffset _start = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    [Test]
    public void Extend_ClosesInterval_WhenMaximumIsReached()
    {
        // Arrange
        var interval = Interval(TimeSpan.FromSeconds(295));

        // Act
        interval.Extend(TimeSpan.FromSeconds(5));

        // Assert
        interval.IsClosed.ShouldBeTrue();
        interval.Duration.ShouldBe(TimeSpan.FromMinutes(5));
    }

    [Test]
    public void Extend_KeepsIntervalOpen_WhenMaximumIsNotReached()
    {
        // Arrange
        var interval = Interval(TimeSpan.FromSeconds(294));

        // Act
        interval.Extend(TimeSpan.FromSeconds(5));

        // Assert
        interval.IsClosed.ShouldBeFalse();
        interval.Duration.ShouldBe(TimeSpan.FromSeconds(299));
    }

    [Test]
    public void Extend_Throws_WhenIntervalIsClosed()
    {
        // Arrange
        var interval = Interval(TimeSpan.FromSeconds(5));
        interval.Close();

        // Act and Assert
        Should.Throw<InvalidOperationException>(() => interval.Extend(TimeSpan.FromSeconds(5)));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Extend_Throws_WhenTimeIsNotPositive(int seconds)
    {
        // Arrange
        var interval = Interval(TimeSpan.FromSeconds(5));

        // Act and Assert
        Should.Throw<ArgumentOutOfRangeException>(() => interval.Extend(TimeSpan.FromSeconds(seconds)));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Constructor_Throws_WhenDurationIsNotPositive(int seconds) =>
        // Act and Assert
        Should.Throw<ArgumentOutOfRangeException>(() => Interval(TimeSpan.FromSeconds(seconds)));

    [Test]
    public void Move_ShiftsStartAndClearsRun_WhenIntervalIsProvisional()
    {
        // Arrange
        var interval = new UsageInterval(SidA, _start, TimeSpan.FromSeconds(5), Guid.NewGuid());
        interval.Close();

        // Act
        interval.Move(TimeSpan.FromDays(-1));

        // Assert
        interval.StartedAt.ShouldBe(_start.AddDays(-1));
        interval.ProvisionalRun.ShouldBeNull();
        interval.Duration.ShouldBe(TimeSpan.FromSeconds(5));
        interval.IsClosed.ShouldBeTrue();
    }

    [Test]
    public void Move_Throws_WhenIntervalIsNotProvisional()
    {
        // Arrange
        var interval = Interval(TimeSpan.FromSeconds(5));

        // Act and Assert
        Should.Throw<InvalidOperationException>(() => interval.Move(TimeSpan.FromDays(1)));
    }

    private static UsageInterval Interval(TimeSpan duration) => new(SidA, _start, duration);
}
