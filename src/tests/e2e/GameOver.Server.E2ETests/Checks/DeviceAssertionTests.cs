using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameOver.Server.E2ETests.Api.Models;
using GameOver.Server.E2ETests.Devices;

namespace GameOver.Server.E2ETests.Checks;

public sealed class DeviceAssertionTests
{
    [Test]
    public void Create_SignsClaims_WhenIdentityIsGiven()
    {
        // Arrange
        using var key = RSA.Create(2048);
        var now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        // Act
        var parts = DeviceAssertion.Create(Identity(), key, now).Split('.');

        // Assert
        var header = Decode(parts[0]);
        header.GetProperty("alg").GetString().ShouldBe("RS256");
        header.GetProperty("kid").GetString().ShouldBe("key-1");
        var claims = Decode(parts[1]);
        claims.GetProperty("iss").GetString().ShouldBe("subject-1");
        claims.GetProperty("sub").GetString().ShouldBe("subject-1");
        claims.GetProperty("aud").GetString().ShouldBe("http://issuer");
        claims.GetProperty("iat").GetInt64().ShouldBe(now.ToUnixTimeSeconds());
        claims.GetProperty("exp").GetInt64().ShouldBe(now.ToUnixTimeSeconds() + 240);
        IsSignedBy(key, parts).ShouldBeTrue();
    }

    private static bool IsSignedBy(RSA key, string[] parts) =>
        key.VerifyData(
            Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"),
            Base64Url.DecodeFromChars(parts[2]),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        );

    private static JsonElement Decode(string part) => JsonElement.Parse(Base64Url.DecodeFromChars(part));

    private static PairingIdentityResponse Identity() =>
        new(Guid.NewGuid(), "subject-1", "key-1", new Uri("http://issuer/token"), "http://issuer", ["openid"]);
}
