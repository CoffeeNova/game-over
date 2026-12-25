using System.Diagnostics;
using GameOver.Shared.Policy.Days;
using Microsoft.Extensions.Logging;

namespace GameOver.Windows.Application.Time;

// ADR-0010, update of 2026-12-25.
internal sealed class ServiceClock : IServiceClock
{
    private readonly IUptimeClock _uptime;
    private readonly ILogger<ServiceClock> _logger;
    private readonly Lock _gate = new();
    private readonly Guid _runId = Guid.NewGuid();
    private DateTimeOffset _anchor;
    private TimeSpan _anchoredAt;
    private TimeSpan? _correction;
    private string? _timeZoneId;
    private bool _unknownZoneReported;

    // The only read of the PC's clock, so that the error of a run is one constant.
    public ServiceClock(TimeProvider time, IUptimeClock uptime, ILogger<ServiceClock> logger)
    {
        _uptime = uptime;
        _logger = logger;
        Anchor(time.GetUtcNow());
    }

    public ClockReading Read()
    {
        lock (_gate)
        {
            var now = Now;
            return new ClockReading(now, _runId, _correction, _timeZoneId, DayOf(now, _timeZoneId));
        }
    }

    public void Restore(DateTimeOffset? lastKnownAt, string? timeZoneId)
    {
        lock (_gate)
        {
            if (_correction is not null)
                return;

            _timeZoneId = timeZoneId;
            if (lastKnownAt is { } known && known > Now)
                ContinueFrom(known);
        }
    }

    public void Synchronize(DateTimeOffset serverTime, string timeZoneId)
    {
        lock (_gate)
        {
            var before = Now;
            Anchor(serverTime);
            if (_correction is null)
                Verify(_anchor - before);

            AcceptTimeZone(timeZoneId);
        }
    }

    private DateTimeOffset Now => _anchor + (_uptime.Elapsed - _anchoredAt);

    private static CurrentDay DayOf(DateTimeOffset now, string? timeZoneId)
    {
        if (timeZoneId is null)
            return new DayUnknown();

        return FamilyCalendar.Day(now, timeZoneId) switch
        {
            FamilyDay day => day,
            UnknownTimeZoneError => new DayUnknown(),
            null => throw new UnreachableException(),
        };
    }

    private void Anchor(DateTimeOffset now)
    {
        _anchor = now.ToUniversalTime();
        _anchoredAt = _uptime.Elapsed;
    }

    private void ContinueFrom(DateTimeOffset lastKnownAt)
    {
        Anchor(lastKnownAt);
        _logger.LogInformation("The PC clock is behind the last known time, which is used instead.");
    }

    private void Verify(TimeSpan correction)
    {
        _correction = correction;
        _logger.LogInformation(
            "The time is verified by the server. Correction: {CorrectionSeconds} seconds.",
            (long)Math.Round(correction.TotalSeconds)
        );
    }

    // The ID stays out of the log.
    private void AcceptTimeZone(string timeZoneId)
    {
        if (FamilyCalendar.Day(_anchor, timeZoneId) is UnknownTimeZoneError)
        {
            ReportUnknownZone();
            return;
        }

        _unknownZoneReported = false;
        _timeZoneId = timeZoneId;
    }

    private void ReportUnknownZone()
    {
        if (_unknownZoneReported)
            return;

        _unknownZoneReported = true;
        _logger.LogWarning("The time zone of the family is unknown to this version. The previous one stays in use.");
    }
}
