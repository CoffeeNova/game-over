using GameOver.IdentityProvider.E2ETests.Login;
using Microsoft.Playwright;

namespace GameOver.IdentityProvider.E2ETests.Checks;

public sealed class RedirectCaptureTests
{
    [Test]
    public async Task WaitForCode_ReturnsMatchingCode_WhenOtherStateArrivedFirst()
    {
        // Arrange
        using var capture = NewCapture();
        capture.Record(new Uri("http://localhost:5090/signin-oidc?code=old&state=first"));
        capture.Record(new Uri("http://localhost:5090/signin-oidc?code=new&state=second"));

        // Act
        var code = await capture.WaitForCode("second", TimeSpan.FromSeconds(1), CancellationToken.None);

        // Assert
        code.ShouldBe("new");
        var oldRemains = await capture.ReceivesCode("first", TimeSpan.Zero, CancellationToken.None);
        oldRemains.ShouldBeTrue();
    }

    [Test]
    public async Task Record_IgnoresDuplicate_WhenSameRequestIsSeenTwice()
    {
        // Arrange
        using var capture = NewCapture();
        var request = NewRequest("http://localhost:5090/signin-oidc?code=example&state=s");
        capture.Record(request);
        capture.Record(request);

        // Act
        var code = await capture.WaitForCode("s", TimeSpan.FromSeconds(1), CancellationToken.None);
        capture.Record(request);
        var duplicate = await capture.ReceivesCode("s", TimeSpan.FromMilliseconds(50), CancellationToken.None);

        // Assert
        code.ShouldBe("example");
        duplicate.ShouldBeFalse();
    }

    [Test]
    public async Task Record_KeepsRedirect_WhenSameUrlArrivesInAnotherRequest()
    {
        // Arrange
        using var capture = NewCapture();
        const string Url = "http://localhost:5090/signout-callback-oidc";
        capture.Record(NewRequest(Url));
        await capture.WaitForPostLogout(TimeSpan.FromSeconds(1), CancellationToken.None);

        // Act
        capture.Record(NewRequest(Url));

        // Assert
        var uri = await capture.WaitForPostLogout(TimeSpan.FromMilliseconds(50), CancellationToken.None);
        uri.ToString().ShouldBe(Url);
    }

    [Test]
    public async Task WaitForPostLogout_ReturnsRedirect_WhenCodeRedirectIsQueued()
    {
        // Arrange
        using var capture = NewCapture();
        capture.Record(new Uri("http://localhost:5090/signin-oidc?code=example&state=s"));
        capture.Record(new Uri("http://localhost:5090/signout-callback-oidc"));

        // Act
        var uri = await capture.WaitForPostLogout(TimeSpan.FromSeconds(1), CancellationToken.None);

        // Assert
        uri.ToString().ShouldBe("http://localhost:5090/signout-callback-oidc");
    }

    [Test]
    public async Task ReceivesCode_ReturnsFalse_WhenNoRedirectArrives()
    {
        // Arrange
        using var capture = NewCapture();

        // Act
        var received = await capture.ReceivesCode("s", TimeSpan.FromMilliseconds(50), CancellationToken.None);

        // Assert
        received.ShouldBeFalse();
    }

    [Test]
    public async Task WaitForCode_ThrowsWithError_WhenMatchingAuthorizationIsRefused()
    {
        // Arrange
        using var capture = NewCapture();
        capture.Record(new Uri("http://localhost:5090/signin-oidc?error=access_denied&state=s"));

        // Act
        var error = await Should.ThrowAsync<InvalidOperationException>(() =>
            capture.WaitForCode("s", TimeSpan.FromSeconds(1), CancellationToken.None)
        );

        // Assert
        error.Message.ShouldContain("access_denied");
    }

    [Test]
    public async Task WaitForCode_ReturnsMatchingCode_WhenUnrelatedRedirectArrivesFirst()
    {
        // Arrange
        using var capture = NewCapture();
        var waiting = capture.WaitForCode("expected", TimeSpan.FromSeconds(1), CancellationToken.None);

        // Act
        capture.Record(new Uri("http://localhost:5090/signin-oidc?code=old&state=other"));
        capture.Record(new Uri("http://localhost:5090/signin-oidc?code=new&state=expected"));
        var code = await waiting;

        // Assert
        code.ShouldBe("new");
    }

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

    private static RedirectCapture NewCapture() => new(Substitute.For<IBrowserContext>());

    private static IRequest NewRequest(string url)
    {
        var request = Substitute.For<IRequest>();
        request.Url.Returns(url);
        return request;
    }
}
