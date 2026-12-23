namespace GameOver.Windows.Application.Agents;

public sealed record AgentStarted(IAgentProcess Process);

public sealed record SessionWithoutUser;

public enum AgentStartStep
{
    ReadUserToken,
    CreateEnvironment,
    CreateProcess,
}

public sealed record AgentStartFailedError(AgentStartStep Step, int Win32Error);

public union StartAgentResult(AgentStarted, SessionWithoutUser, AgentStartFailedError);

// One entry in Failures per process that could not be ended: the Win32 error, or null when it did not exit in time.
public sealed record EndedAgents(int Ended, IReadOnlyList<int?> Failures);

public interface IAgentProcesses
{
    StartAgentResult Start(string executable, int sessionId);

    // Every process that runs exactly this executable, in all sessions.
    Task<EndedAgents> EndAll(string executable, CancellationToken cancellationToken);
}
