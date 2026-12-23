namespace GameOver.Windows.Application.Agents;

public interface IAgentSupervisor
{
    /// <summary>Runs until cancelled, then ends every agent it started.</summary>
    Task Run(CancellationToken cancellationToken);
}
