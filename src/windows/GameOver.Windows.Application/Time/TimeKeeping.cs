using GameOver.Windows.Application.Data;
using GameOver.Windows.Domain.Time;

namespace GameOver.Windows.Application.Time;

internal sealed class TimeKeeping : ITimeKeeping
{
    // A step runs every few seconds; writing the moment at each one would only wear the disk.
    private static readonly TimeSpan _precision = TimeSpan.FromMinutes(1);

    private readonly IServiceClock _clock;
    private readonly IRepository<ClockState> _states;

    public TimeKeeping(IServiceClock clock, IRepository<ClockState> states)
    {
        _clock = clock;
        _states = states;
    }

    public async Task Restore(CancellationToken cancellationToken)
    {
        var state = await Find(cancellationToken);
        _clock.Restore(state.LastKnownAt, state.TimeZoneId);
    }

    public async Task RememberNow(CancellationToken cancellationToken)
    {
        var state = await Find(cancellationToken);
        var reading = _clock.Read();
        if (IsOutdated(state.LastKnownAt, reading))
            state.Remember(reading.Now);
    }

    public async Task Synchronize(DateTimeOffset serverTime, string timeZoneId, CancellationToken cancellationToken)
    {
        _clock.Synchronize(serverTime, timeZoneId);
        var state = await Find(cancellationToken);
        var reading = _clock.Read();
        state.Remember(reading.Now);
        if (reading.TimeZoneId is { } known)
            state.SetTimeZone(known);
    }

    // Back only when verified: after a failed read at start, the PC's clock must not replace the stored moment.
    private static bool IsOutdated(DateTimeOffset? stored, ClockReading reading)
    {
        if (stored is not { } last)
            return true;

        var change = reading.Now - last;
        return change >= _precision || (reading.IsVerified && change <= -_precision);
    }

    private async Task<ClockState> Find(CancellationToken cancellationToken) =>
        await _states.GetById(ClockState.SingleId, cancellationToken)
        ?? throw new InvalidOperationException("The row of the clock state is missing.");
}
