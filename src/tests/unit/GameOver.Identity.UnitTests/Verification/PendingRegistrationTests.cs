using GameOver.Identity.Domain.Verification;

namespace GameOver.Identity.UnitTests.Verification;

public class PendingRegistrationTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    [Test]
    public void IsValidAt_IsTrueBeforeAndFalseAtExpiry()
    {
        // Arrange
        var registration = PendingRegistration.Start(Guid.NewGuid(), "hash", "en-US", "token-hash", _now);

        // Act
        var justBefore = registration.IsValidAt(_now.AddHours(24).AddTicks(-1));
        var atExpiry = registration.IsValidAt(_now.AddHours(24));

        // Assert
        justBefore.ShouldBeTrue();
        atExpiry.ShouldBeFalse();
    }

    [Test]
    public void Start_SetsExpiryFromLifetime()
    {
        // Arrange
        var userId = Guid.NewGuid();

        // Act
        var registration = PendingRegistration.Start(userId, "password-hash", "fr-FR", "token-hash", _now);

        // Assert
        registration.UserId.ShouldBe(userId);
        registration.PasswordHash.ShouldBe("password-hash");
        registration.Locale.ShouldBe("fr-FR");
        registration.TokenHash.ShouldBe("token-hash");
        registration.CreatedAt.ShouldBe(_now);
        registration.ExpiresAt.ShouldBe(_now + PendingRegistration.LinkLifetime);
        PendingRegistration.LinkLifetime.ShouldBe(TimeSpan.FromHours(24));
    }
}
