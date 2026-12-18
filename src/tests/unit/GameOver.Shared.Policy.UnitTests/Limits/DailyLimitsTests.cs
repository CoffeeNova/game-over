using GameOver.Shared.Policy.Limits;

namespace GameOver.Shared.Policy.UnitTests.Limits;

internal sealed class DailyLimitsTests
{
    [Test]
    public void Create_ReturnsLimitPerDay_WhenValuesAreInRange()
    {
        // Act
        var limits = DailyLimits.Create(60, 0, 1440, null, 30, 120, 90);

        // Assert
        limits.For(DayOfWeek.Monday).ShouldBe(60);
        limits.For(DayOfWeek.Tuesday).ShouldBe(0);
        limits.For(DayOfWeek.Wednesday).ShouldBe(1440);
        limits.For(DayOfWeek.Thursday).ShouldBeNull();
        limits.For(DayOfWeek.Friday).ShouldBe(30);
        limits.For(DayOfWeek.Saturday).ShouldBe(120);
        limits.For(DayOfWeek.Sunday).ShouldBe(90);
    }

    [TestCase(-1)]
    [TestCase(1441)]
    public void Create_Throws_WhenLimitIsOutOfRange(int minutes)
    {
        // Act
        Action act = () => _ = DailyLimits.Create(60, 60, 60, 60, 60, 60, minutes);

        // Assert
        Should.Throw<ArgumentOutOfRangeException>(act);
    }

    [Test]
    public void Unlimited_ReturnsNull_WhenAnyDayIsRead()
    {
        // Act
        var minutes = Enum.GetValues<DayOfWeek>().Select(DailyLimits.Unlimited.For);

        // Assert
        minutes.ShouldAllBe(value => value == null);
    }

    [Test]
    public void Equals_ReturnsTrue_WhenValuesAreEqual()
    {
        // Arrange
        var first = DailyLimits.Create(60, 0, 1440, null, 30, 120, 90);
        var second = DailyLimits.Create(60, 0, 1440, null, 30, 120, 90);

        // Act
        var equal = first.Equals(second);

        // Assert
        equal.ShouldBeTrue();
    }
}
