namespace GameOver.Windows.Application.Agents;

internal interface ILeftoverAgents
{
    Task EndAll(CancellationToken cancellationToken);
}
