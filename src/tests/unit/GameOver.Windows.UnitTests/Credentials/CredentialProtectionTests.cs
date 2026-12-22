using GameOver.Windows.Application.Credentials;

namespace GameOver.Windows.UnitTests.Credentials;

public class CredentialProtectionTests
{
    private static readonly byte[] _secret = [1, 2, 3];
    private static readonly byte[] _blob = [9, 8, 7];

    private IUserDataProtection _data = null!;
    private IThreadIdentity _identity = null!;

    [SetUp]
    public void SetUp()
    {
        _data = Substitute.For<IUserDataProtection>();
        _identity = Substitute.For<IThreadIdentity>();
    }

    [Test]
    public void Protect_ReturnsProtectedBytes_WhenThreadDoesNotImpersonate()
    {
        // Arrange
        _data.Protect(_secret).Returns(_blob);

        // Act
        var blob = Create().Protect(_secret);

        // Assert
        blob.ShouldBe(_blob);
    }

    [Test]
    public void Unprotect_ReturnsSecret_WhenThreadDoesNotImpersonate()
    {
        // Arrange
        _data.Unprotect(_blob).Returns((UnprotectResult)_secret);

        // Act
        var result = Create().Unprotect(_blob);

        // Assert
        result.Value.ShouldBeOfType<byte[]>().ShouldBe(_secret);
    }

    [Test]
    public void Protect_ThrowsWithoutProtecting_WhenThreadImpersonates()
    {
        // Arrange
        _identity.IsImpersonating.Returns(true);

        // Act
        Action protect = () => Create().Protect(_secret);

        // Assert
        protect.ShouldThrow<InvalidOperationException>();
        _data.DidNotReceiveWithAnyArgs().Protect(default!);
    }

    [Test]
    public void Unprotect_ThrowsWithoutUnprotecting_WhenThreadImpersonates()
    {
        // Arrange
        _identity.IsImpersonating.Returns(true);

        // Act
        Action unprotect = () => Create().Unprotect(_blob);

        // Assert
        unprotect.ShouldThrow<InvalidOperationException>();
        _data.DidNotReceiveWithAnyArgs().Unprotect(default!);
    }

    private CredentialProtection Create() => new CredentialProtection(_data, _identity);
}
