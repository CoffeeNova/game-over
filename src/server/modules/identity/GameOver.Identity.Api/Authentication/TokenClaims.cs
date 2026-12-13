using System.Security.Claims;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Contracts.Parents;

namespace GameOver.Identity.Api.Authentication;

internal static class TokenClaims
{
    public const string Issuer = "iss";
    public const string Subject = "sub";
    public const string AuthorizedParty = "azp";
    public const string ClientId = "client_id";
    public const string Email = "email";
    public const string EmailVerified = "email_verified";
    public const string Actor = "act";
    public const string MayAct = "may_act";

    // Only an ID token carries these. An access token for the parent client never does, so a token that has one
    // is an ID token presented as an access token.
    public static IReadOnlyList<string> IdTokenOnly { get; } = ["nonce", "at_hash", "c_hash"];

    extension(ClaimsPrincipal principal)
    {
        public ProviderAccount? ToProviderAccount() =>
            SingleValue(principal, Issuer) is { Length: > 0 } issuer
            && SingleValue(principal, Subject) is { Length: > 0 } subject
                ? new ProviderAccount(issuer, subject)
                : null;

        // act and may_act mark a delegated or impersonated token (RFC 8693 section 4), which no API caller may use.
        public bool HasForbiddenMarkers() =>
            principal.FindFirst(Actor) is not null
            || principal.FindFirst(MayAct) is not null
            || IdTokenOnly.Any(type => principal.FindFirst(type) is not null);

        // A token must not bring its own copy of a claim the API sets after validation.
        public void RemoveInternalClaims()
        {
            foreach (var identity in principal.Identities)
            {
                var claims = identity.Claims.Where(claim => IsInternal(claim.Type)).ToArray();
                foreach (var claim in claims)
                    identity.RemoveClaim(claim);
            }
        }
    }

    // FindFirst matches the claim type case-insensitively, so a token with SUB and sub would be read as either. The
    // adapter's shape check compares exact types, so here the exact claim must be the only one up to case.
    private static string? SingleValue(ClaimsPrincipal principal, string type)
    {
        var claims = principal.Claims.Where(claim =>
            string.Equals(claim.Type, type, StringComparison.OrdinalIgnoreCase)
        );
        return claims.Take(2).ToList() is [{ } only] && only.Type == type ? only.Value : null;
    }

    private static bool IsInternal(string type) => ParentClaims.All.Contains(type) || DeviceClaims.All.Contains(type);
}
