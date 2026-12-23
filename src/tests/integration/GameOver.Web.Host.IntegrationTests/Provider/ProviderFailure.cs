namespace GameOver.Web.Host.IntegrationTests.Provider;

internal enum ProviderFailure
{
    None,
    RefuseAuthorization,
    NoRefreshToken,
    RefuseRenewal,

    // Discovery and keys still answer; the token endpoint does not.
    Unavailable,
    RefuseRevocation,
}
