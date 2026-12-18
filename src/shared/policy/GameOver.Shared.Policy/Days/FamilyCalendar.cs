using NodaTime;

namespace GameOver.Shared.Policy.Days;

public static class FamilyCalendar
{
    /// <summary>Returns the family day that contains <paramref name="now" />.</summary>
    /// <param name="now">The instant; its offset does not matter.</param>
    /// <param name="timeZoneId">IANA time zone ID of the family, resolved with NodaTime's embedded TZDB.</param>
    public static FamilyDayResult Day(DateTimeOffset now, string timeZoneId)
    {
        ArgumentNullException.ThrowIfNull(timeZoneId);
        var zone = DateTimeZoneProviders.Tzdb.GetZoneOrNull(timeZoneId);
        if (zone is null)
            return new UnknownTimeZoneError(timeZoneId);

        var date = Instant.FromDateTimeOffset(now).InZone(zone).Date;
        return new FamilyDay(date.ToDateOnly(), StartOf(date, zone), StartOf(date.PlusDays(1), zone));
    }

    // AtStartOfDay returns the first valid instant of the date, also when local midnight is skipped.
    private static DateTimeOffset StartOf(LocalDate date, DateTimeZone zone) =>
        zone.AtStartOfDay(date).ToInstant().ToDateTimeOffset();
}
