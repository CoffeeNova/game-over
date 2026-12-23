namespace GameOver.Windows.Domain.Accounting;

public sealed class UsageInterval : AggregateRoot
{
    public static readonly TimeSpan MaximumDuration = TimeSpan.FromMinutes(5);

    public UsageInterval(string sid, DateTimeOffset startedAt, TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        Sid = sid;
        StartedAt = startedAt;
        Duration = duration;
    }

    public string Sid { get; private init; }

    public DateTimeOffset StartedAt { get; private init; }

    public TimeSpan Duration { get; private set; }

    public bool IsClosed { get; private set; }

    public DateTimeOffset EndedAt => StartedAt + Duration;

    public void Extend(TimeSpan by)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(by, TimeSpan.Zero);
        if (IsClosed)
            throw new InvalidOperationException("A closed usage interval cannot be extended.");

        Duration += by;
        IsClosed = Duration >= MaximumDuration;
    }

    public void Close() => IsClosed = true;
}
