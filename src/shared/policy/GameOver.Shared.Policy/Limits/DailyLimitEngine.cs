using System.Diagnostics;
using GameOver.Shared.Policy.Days;

namespace GameOver.Shared.Policy.Limits;

// Rule: ADR-0027. On the evaluated PC the child gets the smaller remainder of the device limit and the shared limit.
public static class DailyLimitEngine
{
    private const long SecondsPerMinute = 60;

    /// <exception cref="ArgumentException">
    /// The input is null, has negative usage, a grant below 1 minute, or the same PC twice in the usage.
    /// </exception>
    public static DailyLimitResult Evaluate(DailyLimitInput input)
    {
        Validate(input);
        return FamilyCalendar.Day(input.Now, input.TimeZoneId) switch
        {
            FamilyDay day => Evaluate(input, day),
            UnknownTimeZoneError unknown => unknown,
            null => throw new UnreachableException(),
        };
    }

    private static DailyLimitEvaluation Evaluate(DailyLimitInput input, FamilyDay day)
    {
        var weekday = day.Date.DayOfWeek;
        var deviceLeft = Remainder(
            input.Policy.Device.For(weekday),
            DeviceGrantMinutes(input),
            DeviceUsageSeconds(input)
        );
        var sharedLeft = Remainder(
            input.Policy.Shared.For(weekday),
            SharedGrantMinutes(input),
            SharedUsageSeconds(input)
        );
        var secondsLeft = Smaller(deviceLeft, sharedLeft);
        return new DailyLimitEvaluation(secondsLeft is null or > 0, secondsLeft, day.Date, day.End);
    }

    // Grants for all PCs and grants for this PC raise the device limit.
    private static long DeviceGrantMinutes(DailyLimitInput input) =>
        input.Grants.Where(grant => grant.DeviceId is null || grant.DeviceId == input.DeviceId).Sum(Minutes);

    // Every grant raises the shared limit, also one for another PC, so that PC gets its full grant (variant A).
    private static long SharedGrantMinutes(DailyLimitInput input) => input.Grants.Sum(Minutes);

    private static long Minutes(GrantedTime grant) => grant.Minutes;

    private static long DeviceUsageSeconds(DailyLimitInput input) =>
        input.Usage.FirstOrDefault(usage => usage.DeviceId == input.DeviceId)?.Seconds ?? 0;

    private static long SharedUsageSeconds(DailyLimitInput input) => input.Usage.Sum(usage => usage.Seconds);

    private static long? Remainder(int? limitMinutes, long grantMinutes, long usedSeconds) =>
        limitMinutes is { } limit ? Math.Max(0, (limit + grantMinutes) * SecondsPerMinute - usedSeconds) : null;

    private static long? Smaller(long? first, long? second)
    {
        if (first is null)
            return second;
        return second is null ? first : Math.Min(first.Value, second.Value);
    }

    private static void Validate(DailyLimitInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(input.Policy);
        ArgumentNullException.ThrowIfNull(input.Usage);
        ArgumentNullException.ThrowIfNull(input.Grants);
        ValidateUsage(input);
        foreach (var grant in input.Grants)
            ArgumentOutOfRangeException.ThrowIfLessThan(grant.Minutes, 1, nameof(input));
    }

    private static void ValidateUsage(DailyLimitInput input)
    {
        HashSet<Guid> devices = [];
        foreach (var usage in input.Usage)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(usage.Seconds, nameof(input));
            if (!devices.Add(usage.DeviceId))
                throw new ArgumentException("A PC appears more than once in the usage.", nameof(input));
        }
    }
}
