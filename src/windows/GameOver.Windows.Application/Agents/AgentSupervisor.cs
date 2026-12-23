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

        if (leftovers.Failed > 0)
            _logger.LogWarning("{Count} agents of an earlier service run could not be ended.", leftovers.Failed);
    }

    // The source also stops the loop when one supervision fails; End then rethrows that failure.
    private async Task FollowSessions(CancellationToken cancellationToken)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Dictionary<SignIn, Supervision> running = [];
        try
        {
            await foreach (var sessions in _sessions.Watch(stop.Token))
                await Apply(sessions, running, stop);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Nothing is lost: a failure is still held by its supervision.
        }
        finally
        {
            await End(running, [.. running.Keys]);
        }
    }

    // Ending comes first, so a reused session never has two agents.
    private async Task Apply(
        IReadOnlyList<UserSession> sessions,
        Dictionary<SignIn, Supervision> running,
        CancellationTokenSource stop
    )
    {
        var signIns = sessions.Select(session => new SignIn(session.SessionId, session.UserSid)).ToHashSet();
        await End(running, [.. running.Keys.Where(signIn => !signIns.Contains(signIn))]);
        foreach (var signIn in signIns.Where(signIn => !running.ContainsKey(signIn)))
            running.Add(signIn, StartSupervision(signIn.SessionId, stop));
    }

    // On the thread pool, so a slow start in one session does not hold up the others.
    private Supervision StartSupervision(int sessionId, CancellationTokenSource stop)
    {
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        var task = Task.Run(() => Supervise(sessionId, stop, cancellation.Token), CancellationToken.None);
        return new Supervision(cancellation, task);
    }

    private async Task Supervise(int sessionId, CancellationTokenSource stop, CancellationToken cancellationToken)
    {
        try
        {
            await new SessionAgent(sessionId, _processes, _executable, _time, _logger).Run(cancellationToken);
        }
        catch
        {
            await stop.CancelAsync();
            throw;
        }
    }

    private static async Task End(Dictionary<SignIn, Supervision> running, IReadOnlyList<SignIn> signIns)
    {
        var ending = signIns.Select(signIn => running[signIn]).ToList();
        foreach (var supervision in ending)
            await supervision.Cancellation.CancelAsync();

        await Task.WhenAll(ending.Select(supervision => supervision.Task));
        foreach (var signIn in signIns)
        {
            running.Remove(signIn, out var ended);
            ended?.Cancellation.Dispose();
        }
    }

    // Windows reuses session numbers, so the number alone does not name a sign-in.
    private sealed record SignIn(int SessionId, string UserSid);

    private sealed record Supervision(CancellationTokenSource Cancellation, Task Task);
}
