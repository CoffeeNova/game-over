namespace GameOver.Windows.Domain.Accounting;

public sealed class UsageInterval : AggregateRoot
{
    public static readonly TimeSpan MaximumDuration = TimeSpan.FromMinutes(5);

    public UsageInterval(string sid, DateTimeOffset startedAt, TimeSpan duration, Guid? provisionalRun = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duration, TimeSpan.Zero);
        Sid = sid;
        StartedAt = startedAt;
        Duration = duration;
        ProvisionalRun = provisionalRun;
    }

    public string Sid { get; private init; }

    public DateTimeOffset StartedAt { get; private set; }

    public TimeSpan Duration { get; private set; }

    public bool IsClosed { get; private set; }

    /// <summary>The run that recorded this interval with a time the server had not verified, otherwise null.</summary>
    public Guid? ProvisionalRun { get; private set; }

    /// <summary>Replaces the provisional time by the real one.</summary>
    public void Move(TimeSpan by)
    {
        if (ProvisionalRun is null)
            throw new InvalidOperationException("Only a usage interval with a provisional time can be moved.");

        StartedAt += by;
        ProvisionalRun = null;
    }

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
