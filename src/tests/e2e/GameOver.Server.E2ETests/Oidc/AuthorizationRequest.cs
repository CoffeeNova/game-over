namespace GameOver.Server.E2ETests.Oidc;

internal sealed record AuthorizationRequest(Uri Url, string State, string CodeVerifier, OidcClientCredentials Client)
{
    // Holds the code verifier and the client secret.
    public override string ToString() => nameof(AuthorizationRequest);
}
