namespace GameOver.Windows.Application.Agents;

internal interface ISessionAgent
{
    Task Run(CancellationToken cancellationToken);
}
