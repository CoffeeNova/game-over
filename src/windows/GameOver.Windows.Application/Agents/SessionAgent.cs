using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace GameOver.Windows.Application.Agents;

internal sealed class SessionAgent : ISessionAgent
{
    private static readonly TimeSpan _exitLimit = TimeSpan.FromSeconds(5);
    private readonly int _sessionId;
    private readonly IAgentProcesses _processes;
    private readonly AgentExecutable _executable;
    private readonly IRestartBackoff _backoff;
    private readonly TimeProvider _time;
    private readonly ILogger<SessionAgent> _logger;
    private RestartDelay? _lastDelay;
    private AgentStartFailedError? _reportedFailure;

    public SessionAgent(
        int sessionId,
        IAgentProcesses processes,
        AgentExecutable executable,
        IRestartBackoff backoff,
        TimeProvider time,
        ILogger<SessionAgent> logger
    )
    {
        _sessionId = sessionId;
        _processes = processes;
        _executable = executable;
        _backoff = backoff;
        _time = time;
        _logger = logger;
    }

    public async Task Run(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
                await StartAndWait(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The session or the service ends. A running agent has been ended before the exception gets here.
        }
    }

    private Task StartAndWait(CancellationToken cancellationToken)
    {
        var startedAt = _time.GetTimestamp();
        return _processes.Start(_executable.Path, _sessionId) switch
        {
            AgentStarted started => Follow(started.Process, startedAt, cancellationToken),
            SessionWithoutUser => Pause(cancellationToken),
            AgentStartFailedError error => PauseAfterFailure(error, cancellationToken),
            null => throw new UnreachableException(),
        };
    }

    private async Task Follow(IAgentProcess process, long startedAt, CancellationToken cancellationToken)
    {
        _reportedFailure = null;
        _logger.LogInformation("Agent started in session {SessionId}.", _sessionId);
        using (process)
            await WaitForExit(process, cancellationToken);

        var delay = NextDelay(_time.GetElapsedTime(startedAt));
        var pause = Task.Delay(delay, _time, cancellationToken);
        _logger.LogInformation(
            "Agent exited in session {SessionId}, next start in {DelaySeconds} seconds.",
            _sessionId,
            delay.TotalSeconds
        );
        await pause;
    }

    private Task PauseAfterFailure(AgentStartFailedError error, CancellationToken cancellationToken)
    {
        if (error != _reportedFailure)
        {
            _reportedFailure = error;
            _logger.LogWarning(
                "Agent start failed in session {SessionId} at {Step} with error {Win32Error}.",
                _sessionId,
                error.Step,
                error.Win32Error
            );
        }

        return Pause(cancellationToken);
    }

    private Task Pause(CancellationToken cancellationToken) =>
        Task.Delay(NextDelay(TimeSpan.Zero), _time, cancellationToken);

    private TimeSpan NextDelay(TimeSpan runTime)
    {
        _lastDelay = _backoff.Next(_lastDelay, runTime);
        return _lastDelay.Duration;
    }

    private async Task WaitForExit(IAgentProcess process, CancellationToken cancellationToken)
    {
        try
        {
            await process.WaitForExit(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await End(process);
            throw;
        }
    }

    private async Task End(IAgentProcess process)
    {
        process.Terminate();
        using var waiting = new CancellationTokenSource();
        try
        {
            await process.WaitForExit(waiting.Token).WaitAsync(_exitLimit, _time, CancellationToken.None);
        }
        catch (TimeoutException)
        {
            await waiting.CancelAsync();
            _logger.LogWarning("The ended agent in session {SessionId} is still running.", _sessionId);
        }
    }
}
