namespace GameOver.Windows.Application.Time;

internal interface IServiceClock
{
    ClockReading Read();

    // No effect once the time is verified.
    void Restore(DateTimeOffset? lastKnownAt, string? timeZoneId);

    void Synchronize(DateTimeOffset serverTime, string timeZoneId);
}
