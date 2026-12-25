namespace GameOver.Web.Host.Provider;

internal interface IProviderTokenClient
{
    Task<RenewalResult> Renew(SessionTokens tokens, string subject);

    Task<RevocationResult> Revoke(string refreshToken);
}
