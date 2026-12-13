using GameOver.Identity.Domain.Parents;

namespace GameOver.Identity.UnitTests.Parents;

public sealed class ParentTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);

    [Test]
    public void UpdateEmail_ReplacesEmail_WhenNewVerifiedEmailDiffers()
    {
        // Arrange
        var parent = Parent.Create("https://issuer.test", "subject", "old@example.com", null, _now);

        // Act
        var changed = parent.UpdateEmail("new@example.com");

        // Assert
        changed.ShouldBeTrue();
        parent.Email.ShouldBe("new@example.com");
    }

    [TestCase(null)]
    [TestCase("old@example.com")]
    public void UpdateEmail_KeepsEmail_WhenNoNewVerifiedEmail(string? verifiedEmail)
    {
        // Arrange
        var parent = Parent.Create("https://issuer.test", "subject", "old@example.com", null, _now);

        // Act
        var changed = parent.UpdateEmail(verifiedEmail);

        // Assert
        changed.ShouldBeFalse();
        parent.Email.ShouldBe("old@example.com");
    }

    [Test]
    public void ToString_OmitsEmailAndLogin_WhenBothAreStored()
    {
        // Arrange
        var parent = Parent.Create("https://issuer.test", "subject", "parent@example.com", "Pat", _now);

        // Act
        var text = parent.ToString();

        // Assert
        text.ShouldBe($"Parent {parent.Id}");
    }

    [Test]
    public void Create_StoresTrimmedLogin_WhenLoginHasSurroundingSpaces()
    {
        // Arrange

        // Act
        var parent = Parent.Create("https://issuer.test", "subject", null, "  Pat  ", _now);

        // Assert
        parent.Login.ShouldBe("Pat");
    }

    [Test]
    public void UpdateLogin_ReplacesLogin_WhenNewLoginDiffers()
    {
        // Arrange
        var parent = Parent.Create("https://issuer.test", "subject", null, "Pat", _now);

        // Act
        var changed = parent.UpdateLogin("Sam");

        // Assert
        changed.ShouldBeTrue();
        parent.Login.ShouldBe("Sam");
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("Pat")]
    [TestCase(" Pat ")]
    public void UpdateLogin_KeepsLogin_WhenNoNewLogin(string? login)
    {
        // Arrange
        var parent = Parent.Create("https://issuer.test", "subject", null, "Pat", _now);

        // Act
        var changed = parent.UpdateLogin(login);

        // Assert
        changed.ShouldBeFalse();
        parent.Login.ShouldBe("Pat");
    }

    [Test]
    public void UpdateLogin_CutsLogin_WhenLongerThan200Characters()
    {
        // Arrange
        var parent = Parent.Create("https://issuer.test", "subject", null, null, _now);

        // Act
        parent.UpdateLogin(new string('a', 250));

        // Assert
        parent.Login.ShouldBe(new string('a', 200));
    }
}
