using System.Globalization;
using Microsoft.AspNetCore.Authentication;

namespace GameOver.Web.Host.Sessions;

internal static class SessionTokensStorage
{
    // The names under which the OpenIdConnect handler saves tokens.
    private const string AccessToken = "access_token";
    private const string RefreshToken = "refresh_token";
    private const string IdToken = "id_token";
    private const string ExpiresAt = "expires_at";
    private const string RoundTripFormat = "o";

    extension(AuthenticationProperties properties)
    {
        // Replaces every stored token.
        public void Store(SessionTokens tokens) =>
            properties.StoreTokens([
                new() { Name = AccessToken, Value = tokens.AccessToken },
                new() { Name = RefreshToken, Value = tokens.RefreshToken },
                new() { Name = IdToken, Value = tokens.IdToken },
                new()
                {
                    Name = ExpiresAt,
                    Value = tokens.ExpiresAt.ToString(RoundTripFormat, CultureInfo.InvariantCulture),
                },
            ]);

        // Null when a token is missing.
        public SessionTokens? ReadTokens() =>
            properties.GetTokenValue(AccessToken) is { Length: > 0 } accessToken
            && properties.GetTokenValue(RefreshToken) is { Length: > 0 } refreshToken
            && properties.GetTokenValue(IdToken) is { Length: > 0 } idToken
            && DateTimeOffset.TryParseExact(
                properties.GetTokenValue(ExpiresAt),
                RoundTripFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var expiresAt
            )
                ? new SessionTokens(accessToken, refreshToken, idToken, expiresAt)
                : null;
    }
}
