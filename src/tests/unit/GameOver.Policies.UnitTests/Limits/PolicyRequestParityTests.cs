using System.Reflection;
using GameOver.Shared.Contracts.Policies;
using GameOver.Shared.Policy.Limits;
using RangeAttribute = System.ComponentModel.DataAnnotations.RangeAttribute;

namespace GameOver.Policies.UnitTests.Limits;

public sealed class PolicyRequestParityTests
{
    [Test]
    public void GetCustomAttribute_MatchesEngineRange_WhenWeekdayLimitsAreRead()
    {
        // Arrange
        var weekdays = typeof(WeekdayLimits).GetProperties();

        // Act
        var ranges = weekdays.Select(weekday => weekday.GetCustomAttribute<RangeAttribute>()).ToList();

        // Assert
        ranges.Count.ShouldBe(7);
        ranges.ShouldAllBe(range => range != null);
        ranges.ShouldAllBe(range => Equals(range!.Minimum, 0) && Equals(range.Maximum, DailyLimits.MaxMinutes));
    }
}
