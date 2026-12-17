using Microsoft.Playwright;

namespace GameOver.IdentityProvider.E2ETests.Login;

internal sealed class SecondResponseWatch : IDisposable
{
    private readonly IPage _page;
    private readonly Func<IResponse, bool> _matches;
    private readonly TaskCompletionSource _second = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _count;

    public SecondResponseWatch(IPage page, Func<IResponse, bool> matches)
    {
        _page = page;
        _matches = matches;
        _page.Response += OnResponse;
    }

    public void Dispose()
    {
        _page.Response -= OnResponse;
    }

    // Returns when the second response arrived or the timeout elapsed; a missing second response is not an error.
    public async Task Wait(TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var delay = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await Task.WhenAny(_second.Task, Task.Delay(timeout, delay.Token));
        cancellationToken.ThrowIfCancellationRequested();
        await delay.CancelAsync();
    }

    private void OnResponse(object? sender, IResponse response)
    {
        if (_matches(response) && Interlocked.Increment(ref _count) == 2)
            _second.TrySetResult();
    }
}
