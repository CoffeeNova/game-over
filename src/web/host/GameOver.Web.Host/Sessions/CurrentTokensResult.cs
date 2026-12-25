using GameOver.Web.Host.Provider;

namespace GameOver.Web.Host.Sessions;

internal union CurrentTokensResult(SessionTokens, SessionRefusedError, ProviderUnavailableError);
