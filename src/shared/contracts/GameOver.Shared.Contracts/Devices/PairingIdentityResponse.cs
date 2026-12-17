namespace GameOver.Shared.Contracts.Devices;

/// <summary>The public identity information needed to request a token using the PC's private key.</summary>
public sealed record PairingIdentityResponse(
    Guid DeviceId,
    string Subject,
    string KeyId,
    Uri TokenEndpoint,
    string AssertionAudience,
    IReadOnlyList<string> Scopes
);
