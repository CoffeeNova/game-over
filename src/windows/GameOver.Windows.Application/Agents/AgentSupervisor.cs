using GameOver.Windows.Application.Sessions;

namespace GameOver.Windows.Application.Agents;

internal sealed class AgentSupervisor : IAgentSupervisor
{
    private readonly ISessionTracker _sessions;
    private readonly ILeftoverAgents _leftovers;
    private readonly ISessionAgentFactory _agents;

    public AgentSupervisor(ISessionTracker sessions, ILeftoverAgents leftovers, ISessionAgentFactory agents)
    {
        _sessions = sessions;
        _leftovers = leftovers;
        _agents = agents;
    }

    public async Task Run(CancellationToken cancellationToken)
    {
        try
        {
            await _leftovers.EndAll(cancellationToken);
            await FollowSessions(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A requested stop. FollowSessions has ended its agents before the exception gets here.
        }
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
            await _agents.Create(sessionId).Run(cancellationToken);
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
