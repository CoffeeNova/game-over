using GameOver.Windows.Service.Hosting;

namespace GameOver.Windows.IntegrationTests.Hosting;

internal sealed class FakeServiceConnection : IServiceConnection, IDisposable
{
    private readonly CancellationTokenSource _stopRequested = new();

    public event EventHandler? SessionChanged;

    public CancellationToken StopRequested => _stopRequested.Token;

    // The names of the called methods, in order. Tests add their own entries.
    public List<string> Calls { get; } = [];

    public Exception? ConnectFailure { get; init; }

    public Task Connect()
    {
        Calls.Add(nameof(Connect));
        return ConnectFailure is null ? Task.CompletedTask : Task.FromException(ConnectFailure);
    }

    public void WaitUntilRunning() => Calls.Add(nameof(WaitUntilRunning));

    public Task ReportStopped()
    {
        Calls.Add(nameof(ReportStopped));
        return Task.CompletedTask;
    }

    public void RequestStop() => _stopRequested.Cancel();

    public void ChangeSession() => SessionChanged?.Invoke(this, EventArgs.Empty);

    public void Dispose() => _stopRequested.Dispose();
}
