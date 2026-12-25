using GameOver.Web.Host.Provider;

namespace GameOver.Web.Host.Sessions;

internal interface ISessionTokenStore
{
    Task<CurrentTokensResult> GetCurrent(PanelSession session, CancellationToken cancellationToken);

    bool IsEnded(string sessionId);

    // No cancellation token: a sign-out must finish also when the browser leaves.
    Task<SessionTokens> End(PanelSession session);
}
