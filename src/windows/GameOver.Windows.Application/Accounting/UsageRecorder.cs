using GameOver.Windows.Application.Data;
using GameOver.Windows.Domain.Accounting;

namespace GameOver.Windows.Application.Accounting;

internal sealed class UsageRecorder : IUsageRecorder
{
    private readonly IUsageMeter _meter;
    private readonly IRepository<ControlledAccount> _accounts;
    private readonly IRepository<UsageInterval> _intervals;
    private readonly TimeProvider _time;

    public UsageRecorder(
        IUsageMeter meter,
        IRepository<ControlledAccount> accounts,
        IRepository<UsageInterval> intervals,
        TimeProvider time
    )
    {
        _meter = meter;
        _accounts = accounts;
        _intervals = intervals;
        _time = time;
    }

    public async Task<AccountingStatus> Record(CancellationToken cancellationToken)
    {
        var accounts = await _accounts.List(new ControlledAccounts(), cancellationToken);
        var open = await _intervals.List(new OpenUsageIntervals(), cancellationToken);
        var reading = _meter.Measure(accounts.Select(account => account.Sid).ToHashSet(StringComparer.Ordinal));
        foreach (var interval in open.Where(interval => !Continues(interval, reading)))
            interval.Close();

        if (reading is { Sid: { } sid, Gap: { } gap } && gap > TimeSpan.Zero)
            AddTime(open.FirstOrDefault(interval => !interval.IsClosed), sid, gap);

        return reading.Status;
    }

    public async Task CloseOpen(CancellationToken cancellationToken)
    {
        _meter.Reset();
        foreach (var interval in await _intervals.List(new OpenUsageIntervals(), cancellationToken))
            interval.Close();
    }

    private static bool Continues(UsageInterval interval, UsageReading reading) =>
        reading.Gap is not null && string.Equals(interval.Sid, reading.Sid, StringComparison.Ordinal);

    private void AddTime(UsageInterval? open, string sid, TimeSpan gap)
    {
        if (open is null)
            _intervals.Add(new UsageInterval(sid, _time.GetUtcNow() - gap, gap));
        else
            open.Extend(gap);
    }
}
