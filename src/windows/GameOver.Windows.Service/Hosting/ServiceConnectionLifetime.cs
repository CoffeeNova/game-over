using GameOver.Windows.Application.Sessions;

namespace GameOver.Windows.Service.Hosting;

internal sealed class ServiceConnectionLifetime : IHostLifetime
{
    private readonly IServiceConnection _connection;
    private readonly ISessionTracker _tracker;
    private readonly IHostApplicationLifetime _application;

    public ServiceConnectionLifetime(
        IServiceConnection connection,
        ISessionTracker tracker,
        IHostApplicationLifetime application
    )
    {
        _connection = connection;
        _tracker = tracker;
        _application = application;
    }

    public Task WaitForStartAsync(CancellationToken cancellationToken)
    {
        _connection.SessionChanged += RefreshSessions;
        _connection.StopRequested.Register(_application.StopApplication);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _connection.SessionChanged -= RefreshSessions;
        return Task.CompletedTask;
    }

    private void RefreshSessions(object? sender, EventArgs e) => _tracker.Refresh();
}
