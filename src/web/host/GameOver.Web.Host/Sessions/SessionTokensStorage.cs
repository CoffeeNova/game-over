using System.Globalization;
using GameOver.Web.Host.Provider;
using Microsoft.AspNetCore.Authentication;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace GameOver.Web.Host.Sessions;

internal static class SessionTokensStorage
{
    // The handler's own name, which the library does not publish.
    private const string ExpiresAt = "expires_at";
    private const string RoundTripFormat = "o";

    extension(AuthenticationProperties properties)
    {
        // Replaces every stored token.
        public void Store(SessionTokens tokens) =>
            properties.StoreTokens([
                new() { Name = OpenIdConnectParameterNames.AccessToken, Value = tokens.AccessToken },
                new() { Name = OpenIdConnectParameterNames.RefreshToken, Value = tokens.RefreshToken },
                new() { Name = OpenIdConnectParameterNames.IdToken, Value = tokens.IdToken },
                new()
                {
                    Name = ExpiresAt,
                    Value = tokens.ExpiresAt.ToString(RoundTripFormat, CultureInfo.InvariantCulture),
                },
            ]);

        // Null when a token is missing.
        public SessionTokens? ReadTokens() =>
            properties.GetTokenValue(OpenIdConnectParameterNames.AccessToken) is { Length: > 0 } accessToken
            && properties.GetTokenValue(OpenIdConnectParameterNames.RefreshToken) is { Length: > 0 } refreshToken
            && properties.GetTokenValue(OpenIdConnectParameterNames.IdToken) is { Length: > 0 } idToken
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
