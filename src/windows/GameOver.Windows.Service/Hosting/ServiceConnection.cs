using System.ServiceProcess;

namespace GameOver.Windows.Service.Hosting;

internal sealed class ServiceConnection : ServiceBase, IServiceConnection
{
    private readonly TimeSpan _stopTimeout;
    private readonly CancellationTokenSource _stopRequested = new();
    private readonly ManualResetEventSlim _endReported = new();
    private readonly TaskCompletionSource _connected = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _dispatcherEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ServiceConnection(string serviceName, TimeSpan stopTimeout)
    {
        ServiceName = serviceName;
        CanShutdown = true;
        CanHandleSessionChangeEvent = true;
        _stopTimeout = stopTimeout;
        StopRequested = _stopRequested.Token;
    }

    public event EventHandler? SessionChanged;

    public CancellationToken StopRequested { get; }

    public Task Connect()
    {
        new Thread(RunDispatcher) { IsBackground = true, Name = "Service control dispatcher" }.Start();
        return _connected.Task;
    }

    public Task ReportStopped()
    {
        _endReported.Set();
        return _dispatcherEnded.Task;
    }

    protected override void OnStart(string[] args) => _connected.TrySetResult();

    protected override void OnStop() => RequestStop();

    protected override void OnShutdown() => RequestStop();

    // The notification is only a signal: they can arrive out of order, so the reason and session are not used.
    protected override void OnSessionChange(SessionChangeDescription changeDescription)
    {
        base.OnSessionChange(changeDescription);
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _stopRequested.Dispose();
            _endReported.Dispose();
        }

        base.Dispose(disposing);
    }

    // ServiceBase reports STOPPED when the caller returns.
    private void RequestStop()
    {
        _stopRequested.Cancel();
        _endReported.Wait(_stopTimeout);
    }

    private void RunDispatcher()
    {
        try
        {
            // Returns without an exception when the process was not started by the service control manager.
            Run(this);
            _connected.TrySetException(
                new InvalidOperationException("The process was not started by the service control manager.")
            );
        }
        catch (Exception exception) when (_connected.TrySetException(exception))
        {
            // The caller of Connect gets the exception.
        }
        finally
        {
            _dispatcherEnded.TrySetResult();
        }
    }
}
