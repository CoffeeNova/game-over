namespace GameOver.Web.Host.Provider;

// No cancellation tokens: several requests can share one call, so it must not end with the request that started it.
internal interface IProviderTokenClient
{
    Task<RenewalResult> Renew(SessionTokens tokens, string subject);

    Task<RevocationResult> Revoke(string refreshToken);
}
