using System.Security.Cryptography;
using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.Identity.Domain.Devices;

// The PC's RSA public key, normalized to PEM-encoded SubjectPublicKeyInfo. The upper size bound and the input length
// cap keep a caller from making the API parse or the provider store arbitrarily large keys.
public sealed record DevicePublicKey
{
    public const int MinBits = 2048;
    public const int MaxBits = 4096;
    public const int MaxPemLength = 2048;

    private const string PemLabel = "PUBLIC KEY";

    private DevicePublicKey(string pem, int bits)
    {
        Pem = pem;
        Bits = bits;
    }

    public string Pem { get; }

    public int Bits { get; }

    public static DevicePublicKeyResult Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxPemLength)
            return Invalid();
        if (!PemEncoding.TryFind(text, out var fields) || !IsOnlyBlock(text, fields))
            return Invalid();
        if (!text[fields.Label].Equals(PemLabel, StringComparison.Ordinal))
            return Invalid();
        return FromDer(Convert.FromBase64String(text[fields.Base64Data]));
    }

    public override string ToString() => $"{nameof(DevicePublicKey)} RSA {Bits}";

    private static bool IsOnlyBlock(string text, PemFields fields) =>
        string.IsNullOrWhiteSpace(text[..fields.Location.Start.Value])
        && string.IsNullOrWhiteSpace(text[fields.Location.End.Value..]);

    private static DevicePublicKeyResult FromDer(byte[] der)
    {
        using var rsa = RSA.Create();
        try
        {
            rsa.ImportSubjectPublicKeyInfo(der, out var read);
            if (read != der.Length || rsa.KeySize is < MinBits or > MaxBits)
                return Invalid();
            return new DevicePublicKey(rsa.ExportSubjectPublicKeyInfoPem(), rsa.KeySize);
        }
        // Not an RSA SubjectPublicKeyInfo (another algorithm or malformed DER): an expected input error.
        catch (CryptographicException)
        {
            return Invalid();
        }
    }

    private static ValidationError Invalid() =>
        new([$"The public key must be a PEM-encoded RSA SubjectPublicKeyInfo of {MinBits} to {MaxBits} bits."]);
}

public union DevicePublicKeyResult(DevicePublicKey, ValidationError);
