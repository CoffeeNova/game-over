using System.Security.Cryptography;
using GameOver.Windows.Application.Credentials;
using GameOver.Windows.Infrastructure.Credentials;

namespace GameOver.Windows.IntegrationTests.Credentials;

public class DpapiUserDataProtectionTests
{
    private static readonly byte[] _secret = RandomNumberGenerator.GetBytes(48);

    private readonly DpapiUserDataProtection _protection = new();

    [Test]
    public void Protect_ReturnsBlobThatUnprotectsToSecret_WhenSecretIsGiven()
    {
        // Act
        var blob = _protection.Protect(_secret);
        var result = _protection.Unprotect(blob);

        // Assert
        blob.ShouldNotBe(_secret);
        blob.AsSpan().IndexOf(_secret).ShouldBe(-1);
        result.Value.ShouldBeOfType<byte[]>().ShouldBe(_secret);
    }

    [Test]
    public void Unprotect_ReturnsUnreadable_WhenBlobIsTampered()
    {
        // Arrange
        var blob = _protection.Protect(_secret);
        blob[blob.Length / 2] ^= 0xFF;

        // Act
        var result = _protection.Unprotect(blob);

        // Assert
        result.Value.ShouldBeOfType<CredentialUnreadableError>();
    }

    [TestCase(64)]
    [TestCase(0)]
    public void Unprotect_ReturnsUnreadable_WhenBlobIsNotAProtectedBlob(int length)
    {
        // Act
        var result = _protection.Unprotect(RandomNumberGenerator.GetBytes(length));

        // Assert
        result.Value.ShouldBeOfType<CredentialUnreadableError>();
    }
}
