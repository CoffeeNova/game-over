using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.Identity.Contracts.Devices;

public interface IDevicePublicKeys
{
    /// <summary>Returns normalized RSA SubjectPublicKeyInfo PEM or a validation error.</summary>
    DevicePublicKeyCheckResult Normalize(string publicKey);
}

public sealed record NormalizedDevicePublicKey(string Pem)
{
    // Keeps the PEM out of logs and exception messages.
    public override string ToString() => nameof(NormalizedDevicePublicKey);
}

public union DevicePublicKeyCheckResult(NormalizedDevicePublicKey, ValidationError);
