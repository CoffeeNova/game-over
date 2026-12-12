using System.Security.Cryptography;
using System.Text.Json;
using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

internal sealed record ZitadelServiceAccountKey(string KeyId, string UserId, string PrivateKeyPem)
{
    public override string ToString() => nameof(ZitadelServiceAccountKey);

    public static ZitadelKeyResult Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return ParseObject(document.RootElement);
        }
        catch (JsonException)
        {
            return Invalid();
        }
    }

    private static ZitadelKeyResult ParseObject(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object)
            return Invalid();
        if (!ReadString(json, "keyId", out var keyId) || !ReadString(json, "userId", out var userId))
            return Invalid();
        if (!ReadString(json, "key", out var privateKey) || !IsRsaPrivateKey(privateKey))
            return Invalid();
        return new ZitadelServiceAccountKey(keyId, userId, privateKey);
    }

    private static bool ReadString(JsonElement json, string name, out string value)
    {
        value = string.Empty;
        if (!json.TryGetProperty(name, out var item) || item.ValueKind != JsonValueKind.String)
            return false;
        var text = item.GetString();
        if (string.IsNullOrWhiteSpace(text))
            return false;
        value = text;
        return true;
    }

    private static bool IsRsaPrivateKey(string pem)
    {
        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(pem);
            _ = rsa.ExportParameters(true);
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static ValidationError Invalid() => new(["invalid-service-account-key"]);
}

internal union ZitadelKeyResult(ZitadelServiceAccountKey, ValidationError);
