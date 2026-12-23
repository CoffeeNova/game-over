using GameOver.Windows.Domain.Accounting;

namespace GameOver.Windows.UnitTests.Accounting;

public class UsageIntervalTests
{
    private static readonly DateTimeOffset _start = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    private const string Sid = "S-1-5-21-1-1-1-1001";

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

    [Test]
    public void EndedAt_IsStartPlusDuration_WhenExtended()
    {
        // Arrange
        var interval = Interval(TimeSpan.FromSeconds(5));

        // Act
        interval.Extend(TimeSpan.FromSeconds(7));

        // Assert
        interval.EndedAt.ShouldBe(_start.AddSeconds(12));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Constructor_Throws_WhenDurationIsNotPositive(int seconds) =>
        // Act and Assert
        Should.Throw<ArgumentOutOfRangeException>(() => Interval(TimeSpan.FromSeconds(seconds)));

    private static UsageInterval Interval(TimeSpan duration) => new(Sid, _start, duration);
}
