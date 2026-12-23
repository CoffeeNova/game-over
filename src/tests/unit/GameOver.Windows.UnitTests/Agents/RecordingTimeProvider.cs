using System.Threading.Channels;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Windows.UnitTests.Agents;

// A due time is recorded after its timer exists, so a test that has read it can advance the clock without a race.
internal sealed class RecordingTimeProvider : FakeTimeProvider
{
    private static readonly TimeSpan _waitLimit = TimeSpan.FromSeconds(5);
    private readonly Channel<TimeSpan> _dueTimes = Channel.CreateUnbounded<TimeSpan>();

    public Task<TimeSpan> WaitForDelay(CancellationToken cancellationToken) =>
        _dueTimes.Reader.ReadAsync(cancellationToken).AsTask().WaitAsync(_waitLimit, cancellationToken);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        _dueTimes.Writer.TryWrite(dueTime);
        return timer;
    }
}
