namespace GameOver.Server.E2ETests.Stack;

// Always starts the provider again: also after a failed assertion, a timeout, or a failed stop.
internal sealed class ProviderOutage : IAsyncDisposable
{
    private static readonly TimeSpan _commandTimeout = TimeSpan.FromMinutes(2);

    private readonly Func<CancellationToken, Task> _start;
    private bool _ended;

    private ProviderOutage(Func<CancellationToken, Task> start)
    {
        _start = start;
    }

    public static async Task<ProviderOutage> Begin(
        Func<CancellationToken, Task> stop,
        Func<CancellationToken, Task> start
    )
    {
        var outage = new ProviderOutage(start);
        try
        {
            await Run(stop);
            return outage;
        }
        catch
        {
            await outage.End();
            throw;
        }
    }

    public async Task End()
    {
        if (_ended)
            return;
        await Run(_start);
        _ended = true;
    }

    public async ValueTask DisposeAsync() => await End();

    // Never the test's token. It can be cancelled before the start, and a stop that is cancelled halfway can still
    // finish in the Docker daemon after the start that should undo it.
    private static async Task Run(Func<CancellationToken, Task> command)
    {
        using var timeout = new CancellationTokenSource(_commandTimeout);
        await command(timeout.Token);
    }
}
