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
            principal.FindFirst(Issuer)?.Value is { Length: > 0 } issuer
            && principal.FindFirst(Subject)?.Value is { Length: > 0 } subject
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

    private static bool IsInternal(string type) => ParentClaims.All.Contains(type) || DeviceClaims.All.Contains(type);
}
