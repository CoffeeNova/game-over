using System.Security.Cryptography;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Identity.Domain.Devices;

namespace GameOver.Identity.UnitTests.Devices;

public sealed class DevicePublicKeyTests
{
    [TestCase(2048)]
    [TestCase(3072)]
    [TestCase(4096)]
    public void Parse_ReturnsKey_WhenRsaPublicKeyHasAllowedSize(int bits)
    {
        // Arrange
        var pem = TestKeys.RsaPem(bits);

        // Act
        var result = DevicePublicKey.Parse(pem);

        // Assert
        var key = result.Value.ShouldBeOfType<DevicePublicKey>();
        key.Bits.ShouldBe(bits);
        key.Pem.ShouldBe(pem);
    }

    [Test]
    public void Parse_NormalizesPem_WhenKeyHasSurroundingWhitespaceAndCrLf()
    {
        // Arrange
        var pem = TestKeys.Rsa2048;
        var text = $"\r\n  {pem.ReplaceLineEndings("\r\n")}\r\n";

        // Act
        var result = DevicePublicKey.Parse(text);

        // Assert
        result.Value.ShouldBeOfType<DevicePublicKey>().Pem.ShouldBe(pem);
    }

    [TestCase(1024)]
    [TestCase(1984)]
    public void Parse_ReturnsValidationError_WhenKeyIsTooSmall(int bits)
    {
        // Act
        var result = DevicePublicKey.Parse(TestKeys.RsaPem(bits));

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Parse_ReturnsValidationError_WhenKeyIsTooLarge()
    {
        // Act
        var result = DevicePublicKey.Parse(TestKeys.RsaPem(8192));

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Parse_ReturnsValidationError_WhenKeyIsEllipticCurve()
    {
        // Arrange
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        // Act
        var result = DevicePublicKey.Parse(ecdsa.ExportSubjectPublicKeyInfoPem());

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Parse_ReturnsValidationError_WhenTextIsPrivateKey()
    {
        // Arrange
        using var rsa = RSA.Create(2048);

        // Act
        var result = DevicePublicKey.Parse(rsa.ExportPkcs8PrivateKeyPem());

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Parse_ReturnsValidationError_WhenKeyIsPkcs1()
    {
        // Arrange
        using var rsa = RSA.Create(2048);

        // Act
        var result = DevicePublicKey.Parse(rsa.ExportRSAPublicKeyPem());

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Parse_ReturnsValidationError_WhenTextHasTwoBlocks()
    {
        // Act
        var result = DevicePublicKey.Parse(TestKeys.Rsa2048 + TestKeys.RsaPem(2048));

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Parse_ReturnsValidationError_WhenTextFollowsBlock()
    {
        // Act
        var result = DevicePublicKey.Parse(TestKeys.Rsa2048 + "extra");

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Parse_ReturnsValidationError_WhenDerHasTrailingBytes()
    {
        // Arrange
        using var rsa = RSA.Create(2048);
        byte[] der = [.. rsa.ExportSubjectPublicKeyInfo(), 0];
        var pem = PemEncoding.WriteString("PUBLIC KEY", der);

        // Act
        var result = DevicePublicKey.Parse(pem);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("not a key")]
    [TestCase("-----BEGIN PUBLIC KEY-----\nAAAA\n-----END PUBLIC KEY-----")]
    public void Parse_ReturnsValidationError_WhenTextIsNotAKey(string? text)
    {
        // Act
        var result = DevicePublicKey.Parse(text);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }

    [Test]
    public void Parse_ReturnsValidationError_WhenTextIsLongerThanLimit()
    {
        // Arrange
        var text = TestKeys.Rsa2048 + new string(' ', DevicePublicKey.MaxPemLength);

        // Act
        var result = DevicePublicKey.Parse(text);

        // Assert
        result.Value.ShouldBeOfType<ValidationError>();
    }
}
