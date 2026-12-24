namespace GameOver.Server.E2ETests.Oidc;

internal sealed record OidcClientCredentials(string ClientId, string ClientSecret)
{
    // Holds the client secret.
    public override string ToString() => nameof(OidcClientCredentials);
}
