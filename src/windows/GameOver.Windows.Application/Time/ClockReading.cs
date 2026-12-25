namespace GameOver.Windows.Application.Time;

// Now is UTC. Correction is what server time added to the time of this run, null until server time arrived.
internal sealed record ClockReading(
    DateTimeOffset Now,
    Guid RunId,
    TimeSpan? Correction,
    string? TimeZoneId,
    CurrentDay Day
)
{
    public bool IsVerified => Correction is not null;
}
