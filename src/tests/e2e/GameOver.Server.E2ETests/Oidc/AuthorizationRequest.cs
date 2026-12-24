namespace GameOver.Server.E2ETests.Oidc;

internal sealed record AuthorizationRequest(Uri Url, string State, string CodeVerifier, OidcClientCredentials Client)
{
    public override string ToString() => nameof(AuthorizationRequest);
}
