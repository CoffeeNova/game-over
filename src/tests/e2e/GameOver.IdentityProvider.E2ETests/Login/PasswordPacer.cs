namespace GameOver.IdentityProvider.E2ETests.Login;

internal sealed class PasswordPacer
{
    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(11);
    private readonly TimeProvider _clock;
    private readonly Lock _gate = new();
    private long? _lastStep;

    public PasswordPacer(TimeProvider clock)
    {
        _clock = clock;
    }

    public async Task WaitTurn(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var remaining = RemainingOrRecord();
        while (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining, _clock, cancellationToken);
            remaining = RemainingOrRecord();
        }
    }

    public void Record()
    {
        lock (_gate)
            _lastStep = _clock.GetTimestamp();
    }

    private TimeSpan RemainingOrRecord()
    {
        lock (_gate)
        {
            var now = _clock.GetTimestamp();
            var remaining = _lastStep is { } last ? _interval - _clock.GetElapsedTime(last, now) : TimeSpan.Zero;
            if (remaining <= TimeSpan.Zero)
                _lastStep = now;
            return remaining;
        }
    }
}
