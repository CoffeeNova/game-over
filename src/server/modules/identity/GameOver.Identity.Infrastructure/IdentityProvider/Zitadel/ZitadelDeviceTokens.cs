using System.Security.Claims;
using System.Text;
using System.Text.Json;
using GameOver.Identity.Application.IdentityProvider;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

// The shape of a device access token is provider knowledge (ADR-0024): Zitadel issues a JWT profile grant token with
// client_id equal to sub and no azp. The ID token of the same grant has azp, so it is refused here. The metadata
// claim is an object in the observed v4.22.0 tokens, although Zitadel's claims page shows an array.
internal sealed class ZitadelDeviceTokens : IDeviceTokens
{
    private const string ClientIdClaim = "client_id";
    private const string AuthorizedPartyClaim = "azp";
    private const string SubjectClaim = "sub";

    // Base64 of a 36 character D-format GUID. A longer claim cannot hold a family ID and must not size the stack buffer.
    private const int MaxEncodedFamilyLength = 48;

    public ReadDeviceTokenResult Read(IEnumerable<Claim> claims)
    {
        ArgumentNullException.ThrowIfNull(claims);
        var all = claims.ToList();
        if (!HasDeviceShape(all))
            return new ForeignTokenShapeError();

        return ReadFamily(all);
    }

    private static bool HasDeviceShape(List<Claim> claims)
    {
        if (claims.Any(claim => claim.Type == AuthorizedPartyClaim))
            return false;

        var clientId = Single(claims, ClientIdClaim);
        var subject = Single(claims, SubjectClaim);
        return !string.IsNullOrEmpty(clientId) && string.Equals(clientId, subject, StringComparison.Ordinal);
    }

    // A single-entry array cannot be told apart from the object at the Claim level: the JWT library flattens arrays
    // into one claim per element.
    private static ReadDeviceTokenResult ReadFamily(List<Claim> claims)
    {
        var metadata = Single(claims, ZitadelMetadata.Scope);
        if (metadata is null)
            return new FamilyClaimError();

        var encoded = ReadFamilyValue(metadata);
        return encoded is not null && TryDecodeFamily(encoded, out var familyId)
            ? new DeviceTokenFamily(familyId)
            : new FamilyClaimError();
    }

    private static string? Single(List<Claim> claims, string type)
    {
        var matches = claims.Where(claim => claim.Type == type).Take(2).ToList();
        return matches.Count == 1 ? matches[0].Value : null;
    }

    private static string? ReadFamilyValue(string metadata)
    {
        try
        {
            using var document = JsonDocument.Parse(metadata);
            return FamilyProperty(document.RootElement);
        }
        catch (JsonException)
        {
            // A malformed metadata claim is a family claim problem, reported as an expected error.
            return null;
        }
    }

    private static string? FamilyProperty(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return null;

        var found = root.TryGetProperty(ZitadelMetadata.FamilyKey, out var family);
        return found && family.ValueKind == JsonValueKind.String ? family.GetString() : null;
    }

    private static bool TryDecodeFamily(string encoded, out Guid familyId)
    {
        familyId = Guid.Empty;
        if (encoded.Length > MaxEncodedFamilyLength)
            return false;

        Span<byte> buffer = stackalloc byte[encoded.Length];
        if (!Convert.TryFromBase64String(encoded, buffer, out var written))
            return false;

        var text = Encoding.ASCII.GetString(buffer[..written]);
        return Guid.TryParseExact(text, "D", out familyId);
    }
}
