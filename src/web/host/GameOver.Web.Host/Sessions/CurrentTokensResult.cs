namespace GameOver.Web.Host.Sessions;

internal union CurrentTokensResult(SessionTokens, SessionRefusedError, ProviderUnavailableError);
