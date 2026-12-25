using System.Diagnostics;
using GameOver.Shared.Policy.Days;
using GameOver.Windows.Application.Data;
using GameOver.Windows.Application.Time;
using GameOver.Windows.Domain.Accounting;

namespace GameOver.Windows.Application.Accounting;

internal sealed class UsageToday : IUsageToday
{
    private readonly IRepository<UsageInterval> _intervals;
    private readonly IServiceClock _clock;

    public UsageToday(IRepository<UsageInterval> intervals, IServiceClock clock)
    {
        _intervals = intervals;
        _clock = clock;
    }

    public async Task<UsageTodayResult> Get(string sid, CancellationToken cancellationToken)
    {
        var time = _clock.Read();
        return time.Day switch
        {
            FamilyDay day => new DayUsage(day, await Counted(sid, day, cancellationToken), time.IsVerified),
            DayUnknown unknown => unknown,
            null => throw new UnreachableException(),
        };
    }

    private async Task<TimeSpan> Counted(string sid, FamilyDay day, CancellationToken cancellationToken)
    {
        var intervals = await _intervals.List(new AccountUsageIntervals(sid), cancellationToken);
        return intervals.Aggregate(TimeSpan.Zero, (sum, interval) =>
            sum + day.Overlap(interval.StartedAt, interval.Duration)
        );
    }
}
