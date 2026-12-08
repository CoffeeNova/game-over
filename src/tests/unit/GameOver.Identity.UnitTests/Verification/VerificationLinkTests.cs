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
        var link = VerificationLink.For(baseUrl, "a+b/c=&d");

        // Assert
        link.AbsoluteUri.ShouldBe("https://x.test/verify-email?token=a%2Bb%2Fc%3D%26d");
    }

    [TestCase("https://x.test/app/")]
    [TestCase("https://x.test/app")]
    public void For_KeepsBasePath(string baseUrl)
    {
        // Act
        var link = VerificationLink.For(new Uri(baseUrl), "token-1");

        // Assert
        link.AbsoluteUri.ShouldBe("https://x.test/app/verify-email?token=token-1");
    }
}
