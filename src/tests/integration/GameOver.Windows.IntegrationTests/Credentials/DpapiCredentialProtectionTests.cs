using System.Security.Cryptography;
using System.Security.Principal;
using GameOver.Windows.Application.Credentials;
using GameOver.Windows.Infrastructure.Credentials;

namespace GameOver.Windows.IntegrationTests.Credentials;

public class DpapiCredentialProtectionTests
{
    private static readonly byte[] _secret = RandomNumberGenerator.GetBytes(48);

    private readonly DpapiCredentialProtection _protection = new();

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

    [Test]
    public void Protect_Throws_WhenThreadImpersonates()
    {
        // Act
        var protect = () =>
            WindowsIdentity.RunImpersonated(WindowsIdentity.GetCurrent().AccessToken, () =>
                _protection.Protect(_secret)
            );

        // Assert
        protect.ShouldThrow<InvalidOperationException>();
    }

    [Test]
    public void Unprotect_Throws_WhenThreadImpersonates()
    {
        // Arrange
        var blob = _protection.Protect(_secret);

        // Act
        var unprotect = () =>
        {
            WindowsIdentity.RunImpersonated(WindowsIdentity.GetCurrent().AccessToken, () =>
                _protection.Unprotect(blob)
            );
        };

        // Assert
        unprotect.ShouldThrow<InvalidOperationException>();
    }
}
