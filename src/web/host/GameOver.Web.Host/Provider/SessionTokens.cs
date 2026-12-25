namespace GameOver.Web.Host.Provider;

internal sealed record SessionTokens(string AccessToken, string RefreshToken, string IdToken, DateTimeOffset ExpiresAt)
{
    public override string ToString() => nameof(SessionTokens);
}
