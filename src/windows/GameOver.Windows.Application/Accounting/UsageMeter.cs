using GameOver.Windows.Application.Sessions;
using GameOver.Windows.Application.Time;
using Microsoft.Extensions.Logging;

namespace GameOver.Windows.Application.Accounting;

internal sealed class UsageMeter : IUsageMeter
{
    private readonly ISessionTracker _sessions;
    private readonly IUnbiasedClock _clock;
    private readonly IUptimeClock _uptime;
    private readonly ILogger<UsageMeter> _logger;
    private string? _previousSid;
    private TimeSpan _previousAt;
    private TimeSpan _previousUptime;
    private bool _sessionsUnknown;

    public UsageMeter(ISessionTracker sessions, IUnbiasedClock clock, IUptimeClock uptime, ILogger<UsageMeter> logger)
    {
        _sessions = sessions;
        _clock = clock;
        _uptime = uptime;
        _logger = logger;
    }

    public UsageReading Measure(IReadOnlySet<string> controlledSids)
    {
        if (_sessions.StateAge is not { } age || age > AccountingLimits.MaximumStateAge)
        {
            ReportUnknown();
            Reset();
            return new SessionsUnknown();
        }

        ReportKnown();
        if (FindCountingSid(controlledSids) is { } sid)
            return new Counting(sid, NextGap(sid));

        Reset();
        return new NotCounting();
    }

    public void Reset() => _previousSid = null;

    private string? FindCountingSid(IReadOnlySet<string> controlledSids) =>
        _sessions
            .Current.FirstOrDefault(session =>
                session is { IsActiveConsole: true, IsLocked: false } && controlledSids.Contains(session.UserSid)
            )
            ?.UserSid;

    private TimeSpan? NextGap(string sid)
    {
        var now = _clock.Elapsed;
        var uptime = _uptime.Elapsed;
        var gap = now - _previousAt;
        // The uptime gap also drops a sleep, so that an interval ends where its time ends.
        var continues =
            string.Equals(sid, _previousSid, StringComparison.Ordinal)
            && gap <= AccountingLimits.MaximumGap
            && uptime - _previousUptime <= AccountingLimits.MaximumGap;
        _previousSid = sid;
        _previousAt = now;
        _previousUptime = uptime;
        return continues ? gap : null;
    }

    private void ReportUnknown()
    {
        if (_sessionsUnknown)
            return;

        _sessionsUnknown = true;
        _logger.LogWarning("The Windows sessions are unknown. No screen time is counted until they can be read.");
    }

    private void ReportKnown()
    {
        if (!_sessionsUnknown)
            return;

        _sessionsUnknown = false;
        _logger.LogInformation("The Windows sessions are known again. Screen time is counted.");
    }
}
