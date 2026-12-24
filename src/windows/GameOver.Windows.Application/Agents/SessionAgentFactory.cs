using Microsoft.Extensions.Logging;

namespace GameOver.Windows.Application.Agents;

internal sealed class SessionAgentFactory : ISessionAgentFactory
{
    private readonly IAgentProcesses _processes;
    private readonly AgentExecutable _executable;
    private readonly IRestartBackoff _backoff;
    private readonly TimeProvider _time;
    private readonly ILogger<SessionAgent> _logger;

    public SessionAgentFactory(
        IAgentProcesses processes,
        AgentExecutable executable,
        IRestartBackoff backoff,
        TimeProvider time,
        ILogger<SessionAgent> logger
    )
    {
        _processes = processes;
        _executable = executable;
        _backoff = backoff;
        _time = time;
        _logger = logger;
    }

    public ISessionAgent Create(int sessionId) =>
        new SessionAgent(sessionId, _processes, _executable, _backoff, _time, _logger);
}
