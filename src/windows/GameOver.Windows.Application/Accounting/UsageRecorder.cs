using GameOver.Windows.Application.Data;
using GameOver.Windows.Application.Time;
using GameOver.Windows.Domain.Accounting;

namespace GameOver.Windows.Application.Accounting;

internal sealed class UsageRecorder : IUsageRecorder
{
    private readonly IUsageMeter _meter;
    private readonly IRepository<ControlledAccount> _accounts;
    private readonly IRepository<UsageInterval> _intervals;
    private readonly IServiceClock _clock;
    private readonly ITimeKeeping _timeKeeping;

    public UsageRecorder(
        IUsageMeter meter,
        IRepository<ControlledAccount> accounts,
        IRepository<UsageInterval> intervals,
        IServiceClock clock,
        ITimeKeeping timeKeeping
    )
    {
        _meter = meter;
        _accounts = accounts;
        _intervals = intervals;
        _clock = clock;
        _timeKeeping = timeKeeping;
    }

    public async Task Start(CancellationToken cancellationToken)
    {
        await _timeKeeping.Restore(cancellationToken);
        await CloseOpen(cancellationToken);
    }

    public async Task Record(CancellationToken cancellationToken)
    {
        var accounts = await _accounts.List(new ControlledAccounts(), cancellationToken);
        var open = await _intervals.List(new OpenUsageIntervals(), cancellationToken);
        var reading = _meter.Measure(accounts.Select(account => account.Sid).ToHashSet(StringComparer.Ordinal));
        var time = _clock.Read();
        await MoveProvisional(time, cancellationToken);
        foreach (var interval in open.Where(interval => !Continues(interval, reading)))
            interval.Close();

        if (reading is Counting { Gap: { } gap } counting && gap > TimeSpan.Zero)
            AddTime(open.FirstOrDefault(interval => !interval.IsClosed), counting.Sid, gap, time);

        await _timeKeeping.RememberNow(cancellationToken);
    }

    public async Task CloseOpen(CancellationToken cancellationToken)
    {
        _meter.Reset();
        await MoveProvisional(_clock.Read(), cancellationToken);
        foreach (var interval in await _intervals.List(new OpenUsageIntervals(), cancellationToken))
            interval.Close();

        await _timeKeeping.RememberNow(cancellationToken);
    }

    private static bool Continues(UsageInterval interval, UsageReading reading) =>
        reading is Counting { Gap: not null } counting
        && string.Equals(interval.Sid, counting.Sid, StringComparison.Ordinal);

    // Part of the same save as the rest of the step: a failed save is repeated, and a saved interval is not moved again.
    private async Task MoveProvisional(ClockReading time, CancellationToken cancellationToken)
    {
        if (time.Correction is not { } correction)
            return;

        foreach (var interval in await _intervals.List(new ProvisionalUsageIntervals(time.RunId), cancellationToken))
            interval.Move(correction);
    }

    private void AddTime(UsageInterval? open, string sid, TimeSpan gap, ClockReading time)
    {
        if (open is null)
            _intervals.Add(new UsageInterval(sid, time.Now - gap, gap, time.IsVerified ? null : time.RunId));
        else
            open.Extend(gap);
    }
}
