using GameOver.BuildingBlocks.Contracts.Localization;
using GameOver.Notifications.Contracts.Email;

namespace GameOver.Notifications.UnitTests.Email;

public sealed class EmailRecordsTests
{
    [Test]
    public void ToString_ReturnsOnlyTypeName_WhenVerificationEmail()
    {
        // Arrange
        var email = new VerificationEmail(
            "user@example.test",
            Locale.Default,
            new Uri("https://example.test/v?token=secret")
        );

        // Act
        var text = email.ToString();

        // Assert
        text.ShouldBe("VerificationEmail");
    }

    [Test]
    public void ToString_ReturnsOnlyTypeName_WhenAccountExistsNotice()
    {
        // Arrange
        var notice = new AccountExistsNotice("user@example.test", Locale.Default);

        // Act
        var text = notice.ToString();

        // Assert
        text.ShouldBe("AccountExistsNotice");
    }
}
