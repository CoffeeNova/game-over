using GameOver.Shared.Policy.Days;

namespace GameOver.Shared.Policy.UnitTests.Days;

internal sealed class FamilyDayTests
{
    private static readonly FamilyDay _day = new(
        new DateOnly(2027, 1, 4),
        Utc("2027-01-03T23:00:00Z"),
        Utc("2027-01-04T23:00:00Z")
    );

    [Test]
    public void Overlap_ReturnsDuration_WhenIntervalIsInside() =>
        AssertOverlap("2027-01-04T12:00:00Z", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));

    [TestCase("2027-01-03T22:55:00Z")]
    [TestCase("2027-01-04T23:00:00Z")]
    [TestCase("2027-01-03T12:00:00Z")]
    [TestCase("2027-01-05T12:00:00Z")]
    public void Overlap_ReturnsZero_WhenIntervalIsOutside(string start) =>
        AssertOverlap(start, TimeSpan.FromMinutes(5), TimeSpan.Zero);

    [Test]
    public void Overlap_ReturnsLastPart_WhenIntervalCrossesStart() =>
        AssertOverlap("2027-01-03T22:58:00Z", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(3));

    [Test]
    public void Overlap_ReturnsFirstPart_WhenIntervalCrossesEnd() =>
        AssertOverlap("2027-01-04T22:58:00Z", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(2));

    [TestCase("2027-03-28T12:00:00Z", 23)]
    [TestCase("2027-10-31T12:00:00Z", 25)]
    public void Overlap_ReturnsDayLength_WhenIntervalCoversDay(string now, int hours)
    {
        // Arrange
        var day = FamilyCalendar.Day(Utc(now), "Europe/Berlin").Value.ShouldBeOfType<FamilyDay>();

        // Act
        var overlap = day.Overlap(day.Start.AddHours(-10), TimeSpan.FromHours(48));

        // Assert
        overlap.ShouldBe(TimeSpan.FromHours(hours));
    }

    [Test]
    public void Overlap_IgnoresOffset_WhenStartHasAnotherOffset() =>
        AssertOverlap("2027-01-04T00:58:00+02:00", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(3));

    [Test]
    public void Overlap_Throws_WhenDurationIsNegative()
    {
        // Act and Assert
        Should.Throw<ArgumentOutOfRangeException>(() => _day.Overlap(_day.Start, TimeSpan.FromSeconds(-1)));
    }

    private static DateTimeOffset Utc(string text) =>
        DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    private static void AssertOverlap(string start, TimeSpan duration, TimeSpan expected)
    {
        // Act
        var overlap = _day.Overlap(Utc(start), duration);

        // Assert
        overlap.ShouldBe(expected);
    }
}
