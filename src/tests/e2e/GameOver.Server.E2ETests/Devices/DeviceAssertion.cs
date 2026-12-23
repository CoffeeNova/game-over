using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameOver.Server.E2ETests.Api.Models;

namespace GameOver.Server.E2ETests.Devices;

internal static class DeviceAssertion
{
    private static readonly TimeSpan _lifetime = TimeSpan.FromSeconds(240);

    public static string Create(PairingIdentityResponse identity, RSA key, DateTimeOffset now)
    {
        var header = new
        {
            alg = "RS256",
            kid = identity.KeyId,
            typ = "JWT",
        };
        var claims = new
        {
            iss = identity.Subject,
            sub = identity.Subject,
            aud = identity.AssertionAudience,
            iat = now.ToUnixTimeSeconds(),
            exp = (now + _lifetime).ToUnixTimeSeconds(),
        };
        var signed = $"{Encode(header)}.{Encode(claims)}";
        var signature = key.SignData(
            Encoding.ASCII.GetBytes(signed),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        );
        return $"{signed}.{Base64Url.EncodeToString(signature)}";
    }

    private static string Encode<T>(T part) => Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(part));
}
