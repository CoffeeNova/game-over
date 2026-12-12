using System.Security.Claims;
using GameOver.Identity.Application.IdentityProvider;

namespace GameOver.Identity.Api.Parents;

internal static class TokenClaims
{
    public const string Issuer = "iss";
    public const string Subject = "sub";
    public const string AuthorizedParty = "azp";
    public const string ClientId = "client_id";
    public const string Email = "email";
    public const string EmailVerified = "email_verified";

    // Only an ID token carries these. An access token for the parent client never does, so a token that has one
    // is an ID token presented as an access token.
    public static IReadOnlyList<string> IdTokenOnly { get; } = ["nonce", "at_hash", "c_hash"];

    extension(ClaimsPrincipal principal)
    {
        public ProviderAccount? ToProviderAccount() =>
            principal.FindFirst(Issuer)?.Value is { Length: > 0 } issuer
            && principal.FindFirst(Subject)?.Value is { Length: > 0 } subject
                ? new ProviderAccount(issuer, subject)
                : null;
    }
}
