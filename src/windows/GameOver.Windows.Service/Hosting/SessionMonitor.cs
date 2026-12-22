using GameOver.Windows.Application.Sessions;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.Service.Hosting;

// Reads the sessions at start and then periodically, which repairs a lost notification.
internal sealed class SessionMonitor : BackgroundService
{
    private readonly ISessionTracker _tracker;
    private readonly PeriodicTimer _timer;

    // The timer is created here: ExecuteAsync runs on another thread, after StartAsync has returned.
    public SessionMonitor(ISessionTracker tracker, IOptions<SessionOptions> options, TimeProvider time)
    {
        _tracker = tracker;
        _timer = new PeriodicTimer(options.Value.RefreshInterval, time);
    }

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        _tracker.Refresh();
        return base.StartAsync(cancellationToken);
    }

    public override void Dispose()
    {
        _timer.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (await _timer.WaitForNextTickAsync(stoppingToken))
                _tracker.Refresh();
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping, so no later read is needed.
        }
    }
}
