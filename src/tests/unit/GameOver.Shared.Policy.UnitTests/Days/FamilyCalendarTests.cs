using System.Globalization;
using GameOver.Shared.Policy.Days;

namespace GameOver.Shared.Policy.UnitTests.Days;

internal sealed class FamilyCalendarTests
{
    private const string Berlin = "Europe/Berlin";

    [Test]
    public void Day_ReturnsLocalDateAndBounds_WhenNowIsMidday()
    {
        // Arrange
        var now = Utc("2027-01-04T11:00:00"); // 12:00 in Berlin

        // Act
        var result = FamilyCalendar.Day(now, Berlin);

        // Assert
        result.Value.ShouldBe(
            new FamilyDay(new DateOnly(2027, 1, 4), Utc("2027-01-03T23:00:00"), Utc("2027-01-04T23:00:00"))
        );
    }

    [Test]
    public void Day_ReturnsNextDate_WhenUtcDateIsPreviousDay()
    {
        // Arrange
        var now = Utc("2027-01-03T23:30:00"); // Monday 00:30 in Berlin

        // Act
        var result = FamilyCalendar.Day(now, Berlin);

        // Assert
        result.Value.ShouldBeOfType<FamilyDay>().Date.ShouldBe(new DateOnly(2027, 1, 4));
    }

    [TestCase("2027-01-03T23:00:00.0000000", "2027-01-04")] // 00:00 in Berlin
    [TestCase("2027-01-03T22:59:59.9999999", "2027-01-03")] // one tick before 00:00 in Berlin
    public void Day_SwitchesDate_WhenNowCrossesLocalMidnight(string utc, string expectedDate)
    {
        // Act
        var result = FamilyCalendar.Day(Utc(utc), Berlin);

        // Assert
        result
            .Value.ShouldBeOfType<FamilyDay>()
            .Date.ShouldBe(DateOnly.Parse(expectedDate, CultureInfo.InvariantCulture));
    }

    [TestCase("2027-03-27T23:00:00")] // 00:00 in Berlin
    [TestCase("2027-03-28T10:00:00")] // 12:00 in Berlin, after the switch to summer time
    [TestCase("2027-03-28T21:59:59")] // 23:59:59 in Berlin
    public void Day_Returns23HourDay_WhenDstStarts(string utc)
    {
        // Act
        var result = FamilyCalendar.Day(Utc(utc), Berlin);

        // Assert
        result.Value.ShouldBe(
            new FamilyDay(new DateOnly(2027, 3, 28), Utc("2027-03-27T23:00:00"), Utc("2027-03-28T22:00:00"))
        );
    }

    [TestCase("2027-10-30T22:00:00")] // 00:00 in Berlin
    [TestCase("2027-10-31T12:00:00")] // 13:00 in Berlin, after the switch to winter time
    [TestCase("2027-10-31T22:59:59")] // 23:59:59 in Berlin
    public void Day_Returns25HourDay_WhenDstEnds(string utc)
    {
        // Act
        var result = FamilyCalendar.Day(Utc(utc), Berlin);

        // Assert
        result.Value.ShouldBe(
            new FamilyDay(new DateOnly(2027, 10, 31), Utc("2027-10-30T22:00:00"), Utc("2027-10-31T23:00:00"))
        );
    }

    [TestCase("2027-10-31T00:30:00")] // 02:30 summer time in Berlin
    [TestCase("2027-10-31T01:30:00")] // 02:30 winter time in Berlin
    public void Day_ReturnsSameDay_WhenLocalTimeIsRepeated(string utc)
    {
        // Act
        var result = FamilyCalendar.Day(Utc(utc), Berlin);

        // Assert
        var day = result.Value.ShouldBeOfType<FamilyDay>();
        day.Date.ShouldBe(new DateOnly(2027, 10, 31));
        day.End.ShouldBe(Utc("2027-10-31T23:00:00"));
    }

    [Test]
    public void Day_IgnoresInputOffset_WhenSameInstantHasDifferentOffsets()
    {
        // Arrange
        var utc = Utc("2027-01-04T11:00:00");
        var withOffset = new DateTimeOffset(2027, 1, 4, 16, 0, 0, TimeSpan.FromHours(5));

        // Act
        var fromUtc = FamilyCalendar.Day(utc, Berlin);
        var fromOffset = FamilyCalendar.Day(withOffset, Berlin);

        // Assert
        var day = fromOffset.Value.ShouldBeOfType<FamilyDay>();
        day.ShouldBe(fromUtc.Value);
        day.Start.Offset.ShouldBe(TimeSpan.Zero);
        day.End.Offset.ShouldBe(TimeSpan.Zero);
    }

    [Test]
    public void Day_StartsAtFirstValidInstant_WhenMidnightIsSkipped()
    {
        // Arrange
        var now = Utc("2024-09-08T15:00:00"); // 12:00 in Santiago; clocks went from 00:00 to 01:00 that day

        // Act
        var result = FamilyCalendar.Day(now, "America/Santiago");

        // Assert
        result.Value.ShouldBe(
            new FamilyDay(new DateOnly(2024, 9, 8), Utc("2024-09-08T04:00:00"), Utc("2024-09-09T03:00:00"))
        );
    }

    [TestCase("Not/AZone")]
    [TestCase("W. Europe Standard Time")]
    public void Day_ReturnsUnknownTimeZone_WhenIdIsNotInTzdb(string timeZoneId)
    {
        // Act
        var result = FamilyCalendar.Day(Utc("2027-01-04T11:00:00"), timeZoneId);

        // Assert
        result.Value.ShouldBeOfType<UnknownTimeZoneError>().TimeZoneId.ShouldBe(timeZoneId);
    }

    [Test]
    public void Day_Throws_WhenTimeZoneIdIsNull()
    {
        // Act
        Action act = () => _ = FamilyCalendar.Day(Utc("2027-01-04T11:00:00"), null!);

        // Assert
        Should.Throw<ArgumentNullException>(act);
    }

    private static DateTimeOffset Utc(string value) => DateTimeOffset.Parse(value + "Z", CultureInfo.InvariantCulture);
}
