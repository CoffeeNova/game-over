namespace GameOver.Windows.Domain.Time;

public sealed class ClockState : AggregateRoot
{
    // A PC has one clock state. With a fixed ID the primary key rejects a second row.
    public static readonly Guid SingleId = new("00000000-0000-0000-0000-000000000001");

    public ClockState() => Id = SingleId;

    public DateTimeOffset? LastKnownAt { get; private set; }

    public string? TimeZoneId { get; private set; }

    public void Remember(DateTimeOffset now) => LastKnownAt = now;

    public void SetTimeZone(string timeZoneId) => TimeZoneId = timeZoneId;
}
