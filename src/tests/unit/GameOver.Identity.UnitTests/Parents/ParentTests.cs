using GameOver.Identity.Domain.Parents;

namespace GameOver.Identity.UnitTests.Parents;

public sealed class ParentTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);

    [Test]
    public void UpdateEmail_ReplacesEmail_WhenNewVerifiedEmailDiffers()
    {
        // Arrange
        var parent = Parent.Create("https://issuer.test", "subject", "old@example.com", _now);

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
        var parent = Parent.Create("https://issuer.test", "subject", "old@example.com", _now);

        // Act
        var changed = parent.UpdateEmail(verifiedEmail);

        // Assert
        changed.ShouldBeFalse();
        parent.Email.ShouldBe("old@example.com");
    }

    [Test]
    public void ToString_OmitsEmail()
    {
        // Arrange
        var parent = Parent.Create("https://issuer.test", "subject", "parent@example.com", _now);

        // Act
        var text = parent.ToString();

        // Assert
        text.ShouldBe($"Parent {parent.Id}");
    }
}
