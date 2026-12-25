namespace GameOver.Windows.Application.Time;

internal interface IServiceClock
{
    ClockReading Read();

    // What an earlier run stored. It has no effect once the time is verified.
    void Restore(DateTimeOffset? lastKnownAt, string? timeZoneId);

    // The time is verified from now on.
    void Synchronize(DateTimeOffset serverTime, string timeZoneId);
}
