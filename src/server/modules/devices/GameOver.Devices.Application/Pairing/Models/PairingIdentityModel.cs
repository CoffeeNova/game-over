namespace GameOver.Devices.Application.Pairing.Models;

/// <summary>The public identity information needed by the PC to request a token.</summary>
public sealed record PairingIdentityModel(
    Guid DeviceId,
    string Subject,
    string KeyId,
    Uri TokenEndpoint,
    string AssertionAudience,
    IReadOnlyList<string> Scopes
);
