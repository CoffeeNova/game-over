namespace GameOver.Windows.Application.Agents;

public interface IAgentProcess : IDisposable
{
    Task WaitForExit(CancellationToken cancellationToken);

    void Terminate();
}
