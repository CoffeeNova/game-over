namespace GameOver.Server.E2ETests.Stack;

// Always starts the provider again: also after a failed assertion, a timeout, or a failed stop.
internal sealed class ProviderOutage : IAsyncDisposable
{
    private static readonly TimeSpan _startTimeout = TimeSpan.FromMinutes(2);

    private readonly Func<CancellationToken, Task> _start;
    private bool _ended;

    private ProviderOutage(Func<CancellationToken, Task> start)
    {
        _start = start;
    }

    public static async Task<ProviderOutage> Begin(
        Func<CancellationToken, Task> stop,
        Func<CancellationToken, Task> start,
        CancellationToken cancellationToken
    )
    {
        var outage = new ProviderOutage(start);
        try
        {
            await stop(cancellationToken);
            return outage;
        }
        catch
        {
            await outage.End();
            throw;
        }
    }

    // Has its own time limit: the test's token can already be cancelled.
    public async Task End()
    {
        if (_ended)
            return;
        using var timeout = new CancellationTokenSource(_startTimeout);
        await _start(timeout.Token);
        _ended = true;
    }

    public async ValueTask DisposeAsync() => await End();
}
