namespace GameOver.Server.E2ETests.Oidc;

internal sealed record TokenResponse(string AccessToken, string IdToken)
{
    // Holds tokens.
    public override string ToString() => nameof(TokenResponse);
}
