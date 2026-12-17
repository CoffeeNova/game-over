using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.Identity.Contracts.Devices;

/// <summary>Validates and normalizes public keys submitted by devices.</summary>
public interface IDevicePublicKeys
{
    /// <summary>Returns normalized RSA SubjectPublicKeyInfo PEM or a validation error.</summary>
    DevicePublicKeyCheckResult Normalize(string publicKey);
}

/// <summary>A device public key in normalized PEM format.</summary>
public sealed record NormalizedDevicePublicKey(string Pem)
{
    /// <summary>Returns a description without the PEM.</summary>
    public override string ToString() => nameof(NormalizedDevicePublicKey);
}

/// <summary>The normalized key or the error explaining why the input was rejected.</summary>
public union DevicePublicKeyCheckResult(NormalizedDevicePublicKey, ValidationError);
