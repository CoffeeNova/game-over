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
        var signed = $"{Encode(Header(identity))}.{Encode(Claims(identity, now))}";
        var signature = key.SignData(
            Encoding.ASCII.GetBytes(signed),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        );
        return $"{signed}.{Base64Url.EncodeToString(signature)}";
    }

    private static object Header(PairingIdentityResponse identity) =>
        new
        {
            alg = "RS256",
            kid = identity.KeyId,
            typ = "JWT",
        };

    private static object Claims(PairingIdentityResponse identity, DateTimeOffset now) =>
        new
        {
            iss = identity.Subject,
            sub = identity.Subject,
            aud = identity.AssertionAudience,
            iat = now.ToUnixTimeSeconds(),
            exp = (now + _lifetime).ToUnixTimeSeconds(),
        };

    private static string Encode<T>(T part) => Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(part));
}
