namespace GameOver.Web.Host.Provider;

internal sealed record SessionTokens(string AccessToken, string RefreshToken, string IdToken, DateTimeOffset ExpiresAt)
{
    // The generated text of a record holds every value, and tokens must never reach a log.
    public override string ToString() => nameof(SessionTokens);
}
