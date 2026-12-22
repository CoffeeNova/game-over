using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.Identity.Contracts.Devices;

// PublicKey: the PC's RSA public key as PEM-encoded SubjectPublicKeyInfo ("-----BEGIN PUBLIC KEY-----").
// NotAfter: a create that starts at or after this time is refused with a conflict, before any provider call.
public sealed record CreateDeviceIdentityRequest(
    Guid DeviceId,
    Guid FamilyId,
    string PublicKey,
    DateTimeOffset NotAfter
)
{
    public override string ToString() => $"{nameof(CreateDeviceIdentityRequest)} {DeviceId}";
}

// What the PC needs for the JWT profile grant (RFC 7523): it signs an assertion with issuer and subject Subject,
// header kid KeyId, and audience AssertionAudience, and requests Scopes at TokenEndpoint.
public sealed record DeviceIdentityModel(
    Guid DeviceId,
    string Subject,
    string KeyId,
    Uri TokenEndpoint,
    string AssertionAudience,
    IReadOnlyList<string> Scopes
)
{
    public override string ToString() => $"{nameof(DeviceIdentityModel)} {DeviceId}";
}

public sealed record DeviceIdentityDeactivated(Guid DeviceId);

public union CreateDeviceIdentityResult(
    DeviceIdentityModel,
    ValidationError,
    ConflictError,
    IdentityProviderUnavailableError
);

public union FindDeviceIdentityResult(DeviceIdentityModel, NotFoundError);

public union DeactivateDeviceIdentityResult(DeviceIdentityDeactivated, NotFoundError, IdentityProviderUnavailableError);
