using GameOver.Windows.Application.Agents;

namespace GameOver.Windows.Service.Hosting;

internal sealed class AgentSupervision : BackgroundService
{
    private readonly IAgentSupervisor _supervisor;

    public AgentSupervision(IAgentSupervisor supervisor)
    {
        _supervisor = supervisor;
    }

    // Nothing is caught: an unexpected failure ends the host, because a service without agents must not look healthy.
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => _supervisor.Run(stoppingToken);
}
