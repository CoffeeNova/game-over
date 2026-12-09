using GameOver.Identity.Domain.Verification;

namespace GameOver.Identity.UnitTests.Verification;

public class SentEmailTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    [Test]
    public void Verification_RaisesEventWithEmailLocaleAndToken()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var token = VerificationToken.New();

        // Act
        var sent = SentEmail.Verification(userId, "parent@example.com", "es-ES", token, _now);

        // Assert
        sent.UserId.ShouldBe(userId);
        sent.Kind.ShouldBe(SentEmailKind.Verification);
        sent.SentAt.ShouldBe(_now);
        sent.DomainEvents.ShouldHaveSingleItem()
            .ShouldBe(new VerificationEmailRequested("parent@example.com", "es-ES", token.Value));
    }

    [Test]
    public void AccountExists_RaisesNotice()
    {
        // Arrange
        var userId = Guid.NewGuid();

        // Act
        var sent = SentEmail.AccountExists(userId, "parent@example.com", "it-IT", _now);

        // Assert
        sent.UserId.ShouldBe(userId);
        sent.Kind.ShouldBe(SentEmailKind.AccountExists);
        sent.SentAt.ShouldBe(_now);
        sent.DomainEvents.ShouldHaveSingleItem()
            .ShouldBe(new AccountExistsNoticeRequested("parent@example.com", "it-IT"));
    }

    [Test]
    public void ToString_HidesEmailAndToken()
    {
        // Arrange
        var verification = new VerificationEmailRequested("parent@example.com", "en-US", "secret-token");
        var notice = new AccountExistsNoticeRequested("parent@example.com", "en-US");

        // Act
        var texts = new[] { verification.ToString(), notice.ToString() };

        // Assert
        texts.ShouldBe([nameof(VerificationEmailRequested), nameof(AccountExistsNoticeRequested)]);
    }
}
