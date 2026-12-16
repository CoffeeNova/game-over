using GameOver.IdentityProvider.E2ETests.Login;

namespace GameOver.IdentityProvider.E2ETests.Checks;

public sealed class RedirectCaptureTests
{
    [Test]
    public void ReadCode_ReturnsCode_WhenStateMatches()
    {
        // Arrange
        var uri = new Uri("http://localhost:5090/signin-oidc?code=example-code&state=expected");

        // Act
        var code = RedirectCapture.ReadCode(uri, "expected");

        // Assert
        code.ShouldBe("example-code");
    }

    [Test]
    public void ReadCode_ThrowsWithError_WhenProviderRefusesAuthorization()
    {
        // Arrange
        var uri = new Uri(
            "http://localhost:5090/signin-oidc?error=access_denied&error_description=not+allowed&state=expected"
        );

        // Act
        var error = Should.Throw<InvalidOperationException>(() => RedirectCapture.ReadCode(uri, "expected"));

        // Assert
        error.Message.ShouldContain("access_denied");
        error.Message.ShouldContain("not allowed");
    }

    [Test]
    public void ReadCode_Throws_WhenStateDoesNotMatch()
    {
        // Arrange
        var uri = new Uri("http://localhost:5090/signin-oidc?code=example-code&state=wrong");

        // Act
        var error = Should.Throw<InvalidOperationException>(() => RedirectCapture.ReadCode(uri, "expected"));

        // Assert
        error.Message.ShouldContain("state");
    }
}
