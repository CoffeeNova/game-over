using System.Collections.Concurrent;
using System.Threading.Channels;
using GameOver.Windows.Application.Agents;

namespace GameOver.Windows.UnitTests.Agents;

internal sealed class FakeAgentProcesses : IAgentProcesses
{
    private static readonly TimeSpan _waitLimit = TimeSpan.FromSeconds(5);
    private readonly ConcurrentQueue<string> _calls = new();
    private readonly ConcurrentQueue<int> _starts = new();
    private readonly ConcurrentQueue<string> _executables = new();
    private readonly ConcurrentDictionary<int, Func<StartAgentResult>> _scripts = new();
    private readonly ConcurrentDictionary<int, Channel<FakeAgentProcess>> _started = new();

    public EndedAgents Leftovers { get; set; } = new(0, []);

    // "EndAll", "Start <session>", and "Terminate <session>" in order.
    public IReadOnlyList<string> Calls => [.. _calls];

    public IReadOnlyList<int> Starts => [.. _starts];

    public IReadOnlyList<string> Executables => [.. _executables];

    public void Fail(int sessionId, StartAgentResult result) => _scripts[sessionId] = () => result;

    public void Throw(int sessionId, Exception exception) => _scripts[sessionId] = () => throw exception;

    public void Recover(int sessionId) => _scripts.TryRemove(sessionId, out _);

    public Task<FakeAgentProcess> WaitForStart(int sessionId, CancellationToken cancellationToken) =>
        StartedIn(sessionId).Reader.ReadAsync(cancellationToken).AsTask().WaitAsync(_waitLimit, cancellationToken);

    public StartAgentResult Start(string executable, int sessionId)
    {
        _executables.Enqueue(executable);
        _calls.Enqueue($"Start {sessionId}");
        _starts.Enqueue(sessionId);
        if (_scripts.TryGetValue(sessionId, out var script))
            return script();

        var process = new FakeAgentProcess(() => _calls.Enqueue($"Terminate {sessionId}"));
        StartedIn(sessionId).Writer.TryWrite(process);
        return new AgentStarted(process);
    }

    public Task<EndedAgents> EndAll(string executable, CancellationToken cancellationToken)
    {
        _executables.Enqueue(executable);
        _calls.Enqueue("EndAll");
        return Task.FromResult(Leftovers);
    }

    private Channel<FakeAgentProcess> StartedIn(int sessionId) =>
        _started.GetOrAdd(sessionId, _ => Channel.CreateUnbounded<FakeAgentProcess>());
}
