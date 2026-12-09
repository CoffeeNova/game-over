using GameOver.BuildingBlocks.Contracts.Localization;
using GameOver.Identity.Application.Verification;

namespace GameOver.Identity.UnitTests.Verification;

public class VerificationLinkTests
{
    [Test]
    public void For_EscapesToken()
    {
        // Arrange
        var baseUrl = new Uri("https://x.test");

        // Act
        var link = VerificationLink.For(baseUrl, "a+b/c=&d", Locale.Default);

        // Assert
        link.AbsoluteUri.ShouldBe("https://x.test/verify-email?token=a%2Bb%2Fc%3D%26d&locale=en-US");
    }

    [TestCase("https://x.test/app/")]
    [TestCase("https://x.test/app")]
    public void For_KeepsBasePath(string baseUrl)
    {
        // Act
        var link = VerificationLink.For(new Uri(baseUrl), "token-1", Locale.Default);

        // Assert
        link.AbsoluteUri.ShouldBe("https://x.test/app/verify-email?token=token-1&locale=en-US");
    }

    [Test]
    public void For_AddsRegistrationLocale()
    {
        // Arrange
        var russian = Locale.Match("ru").ShouldNotBeNull();

        // Act
        var link = VerificationLink.For(new Uri("https://x.test"), "token-1", russian);

        // Assert
        link.AbsoluteUri.ShouldBe("https://x.test/verify-email?token=token-1&locale=ru-RU");
    }
}
