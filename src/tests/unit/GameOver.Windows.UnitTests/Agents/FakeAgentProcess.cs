using GameOver.Windows.Application.Agents;

namespace GameOver.Windows.UnitTests.Agents;

internal sealed class FakeAgentProcess : IAgentProcess
{
    private readonly TaskCompletionSource _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Action _onTerminate;
    private volatile bool _ignoresTerminate;
    private volatile bool _isTerminated;
    private volatile bool _isDisposed;

    public FakeAgentProcess(Action onTerminate)
    {
        _onTerminate = onTerminate;
    }

    public bool IsTerminated => _isTerminated;

    public bool IsDisposed => _isDisposed;

    public void Exit() => _exit.TrySetResult();

    public void IgnoreTerminate() => _ignoresTerminate = true;

    public Task WaitForExit(CancellationToken cancellationToken) => _exit.Task.WaitAsync(cancellationToken);

    public void Terminate()
    {
        _onTerminate();
        _isTerminated = true;
        if (!_ignoresTerminate)
            Exit();
    }

    public void Dispose() => _isDisposed = true;
}
