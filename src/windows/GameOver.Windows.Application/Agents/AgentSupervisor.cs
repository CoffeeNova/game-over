using GameOver.Windows.Application.Sessions;
using Microsoft.Extensions.Logging;

namespace GameOver.Windows.Application.Agents;

internal sealed class AgentSupervisor : IAgentSupervisor
{
    private readonly ISessionTracker _sessions;
    private readonly IAgentProcesses _processes;
    private readonly AgentExecutable _executable;
    private readonly TimeProvider _time;
    private readonly ILogger<AgentSupervisor> _logger;

    public AgentSupervisor(
        ISessionTracker sessions,
        IAgentProcesses processes,
        AgentExecutable executable,
        TimeProvider time,
        ILogger<AgentSupervisor> logger
    )
    {
        _sessions = sessions;
        _processes = processes;
        _executable = executable;
        _time = time;
        _logger = logger;
    }

    public async Task Run(CancellationToken cancellationToken)
    {
        try
        {
            await EndLeftovers(cancellationToken);
            await FollowSessions(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A requested stop. FollowSessions has ended its agents before the exception gets here.
        }
    }

    private async Task EndLeftovers(CancellationToken cancellationToken)
    {
        var leftovers = await _processes.EndAll(_executable.Path, cancellationToken);
        if (leftovers.Ended > 0)
            _logger.LogInformation("Ended {Count} agents of an earlier service run.", leftovers.Ended);

        foreach (var error in leftovers.Failures)
            LogLeftoverFailure(error);
    }

    private void LogLeftoverFailure(int? error)
    {
        if (error is null)
            _logger.LogWarning("An ended agent of an earlier service run is still running.");
        else
            _logger.LogWarning("An agent of an earlier service run could not be ended, error {Win32Error}.", error);
    }

    // The source also stops the loop when one supervision fails; awaiting the supervisions then rethrows that failure.
    private async Task FollowSessions(CancellationToken cancellationToken)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        List<Supervision> supervisions = [];
        try
        {
            await foreach (var sessions in _sessions.Watch(stop.Token))
                await Apply(sessions, supervisions, stop);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Nothing is lost: a failure is still held by its supervision.
        }
        finally
        {
            await stop.CancelAsync();
            await Task.WhenAll(supervisions.Select(supervision => supervision.Task));
            RemoveEnded(supervisions);
        }
    }

    // Does not wait for ended agents, so one that is slow to exit does not hold up the other sessions.
    private async Task Apply(
        IReadOnlyList<UserSession> sessions,
        List<Supervision> supervisions,
        CancellationTokenSource stop
    )
    {
        RemoveEnded(supervisions);
        var signIns = sessions.Select(session => new SignIn(session.SessionId, session.UserSid)).ToHashSet();
        foreach (var gone in supervisions.Where(supervision => !signIns.Contains(supervision.SignIn)))
            await gone.Cancellation.CancelAsync();

        signIns.ExceptWith(supervisions.Where(IsActive).Select(supervision => supervision.SignIn));
        foreach (var signIn in signIns)
            supervisions.Add(StartSupervision(signIn, supervisions, stop));
    }

    private static bool IsActive(Supervision supervision) => !supervision.Cancellation.IsCancellationRequested;

    // A failed supervision stays, so that its exception is awaited at the end.
    private static void RemoveEnded(List<Supervision> supervisions)
    {
        foreach (var ended in supervisions.Where(supervision => supervision.Task.IsCompletedSuccessfully).ToList())
        {
            supervisions.Remove(ended);
            ended.Cancellation.Dispose();
        }
    }

    // On the thread pool, so a slow start in one session does not hold up the others.
    private Supervision StartSupervision(SignIn signIn, List<Supervision> supervisions, CancellationTokenSource stop)
    {
        var earlier = Task.WhenAll(
            supervisions
                .Where(supervision => supervision.SignIn.SessionId == signIn.SessionId)
                .Select(supervision => supervision.Task)
        );
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        var task = Task.Run(
            () => Supervise(signIn.SessionId, earlier, stop, cancellation.Token),
            CancellationToken.None
        );
        return new Supervision(signIn, cancellation, task);
    }

    // Waits for the earlier agents of a reused session first, at most up to their exit limit: a process that is stuck
    // after its end must not leave the new user without an agent.
    private async Task Supervise(
        int sessionId,
        Task earlier,
        CancellationTokenSource stop,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await earlier;
            await new SessionAgent(sessionId, _processes, _executable, _time, _logger).Run(cancellationToken);
        }
        catch
        {
            await stop.CancelAsync();
            throw;
        }
    }

    private sealed record SignIn(int SessionId, string UserSid);

    private sealed record Supervision(SignIn SignIn, CancellationTokenSource Cancellation, Task Task);
}
