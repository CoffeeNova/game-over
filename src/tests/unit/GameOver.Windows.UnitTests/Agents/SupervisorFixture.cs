using GameOver.Windows.Application.Agents;
using GameOver.Windows.UnitTests.Sessions;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Windows.UnitTests.Agents;

internal sealed class SupervisorFixture : IAsyncDisposable
{
    private static readonly TimeSpan _waitLimit = TimeSpan.FromSeconds(5);
    private readonly CancellationTokenSource _cancellation = new();
    private readonly AgentSupervisor _supervisor;

    public const string Executable = @"C:\Test\agent\GameOver.Windows.Agent.exe";

    public SupervisorFixture()
    {
        var agents = new SessionAgentFactory(
            Processes,
            new AgentExecutable(Executable),
            new RestartBackoff(),
            Time,
            Logger
        );
        _supervisor = new AgentSupervisor(Sessions.Tracker, Processes, agents);
    }

    public TrackerFixture Sessions { get; } = new();

    public FakeAgentProcesses Processes { get; } = new();

    public RecordingTimeProvider Time { get; } = new();

    public FakeLogger<SessionAgent> Logger { get; } = new();

    public Task Running { get; private set; } = Task.CompletedTask;

    public void Start() => Running = _supervisor.Run(_cancellation.Token);

    public Task Cancel() => _cancellation.CancelAsync();

    public async Task Stop()
    {
        await Cancel();
        await WaitForEnd();
    }

    public Task WaitForEnd() => Running.WaitAsync(_waitLimit, Token);

    public Task<FakeAgentProcess> WaitForStart(int sessionId) => Processes.WaitForStart(sessionId, Token);

    // Lets the next delay pass and returns its length in seconds.
    public async Task<double> PassDelay()
    {
        var delay = await Time.WaitForDelay(Token);
        Time.Advance(delay);
        return delay.TotalSeconds;
    }

    public async ValueTask DisposeAsync()
    {
        if (!Running.IsCompleted)
            await Stop();

        _cancellation.Dispose();
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;
}
