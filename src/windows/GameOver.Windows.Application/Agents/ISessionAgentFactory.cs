namespace GameOver.Windows.Application.Agents;

internal interface ISessionAgentFactory
{
    ISessionAgent Create(int sessionId);
}
