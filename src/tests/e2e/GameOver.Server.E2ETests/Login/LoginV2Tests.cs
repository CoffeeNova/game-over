using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;

namespace GameOver.Server.E2ETests.Login;

public sealed class LoginV2Tests
{
    [Test]
    public async Task Navigate_Returns_WhenFailedRequestWentToClientOrigin()
    {
        // Arrange
        var page = PageFailingAt("http://localhost:5090/signin-oidc?code=x&state=y");
        var login = new LoginV2(page, new PasswordPacer(TimeProvider.System));

        // Act
        var navigate = () =>
            login.Navigate(new Uri("http://localhost:8080/oauth/v2/authorize"), CancellationToken.None);

        // Assert
        await Should.NotThrowAsync(navigate());
    }

    [Test]
    public async Task Navigate_Throws_WhenProviderIsUnreachable()
    {
        // Arrange
        var page = PageFailingAt("http://localhost:8080/oauth/v2/authorize");
        var login = new LoginV2(page, new PasswordPacer(TimeProvider.System));

        // Act
        var error = await Should.ThrowAsync<PlaywrightException>(() =>
            login.Navigate(new Uri("http://localhost:8080/oauth/v2/authorize"), CancellationToken.None)
        );

        // Assert
        error.Message.ShouldContain("ERR_CONNECTION_REFUSED");
    }

    [Test]
    public async Task Navigate_Throws_WhenProviderFailsAfterClientRequest()
    {
        // Arrange
        var page = PageFailingAt("http://localhost:5090/signin-oidc", "http://localhost:8080/oauth/v2/authorize");
        var login = new LoginV2(page, new PasswordPacer(TimeProvider.System));

        // Act
        var error = await Should.ThrowAsync<PlaywrightException>(() =>
            login.Navigate(new Uri("http://localhost:8080/oauth/v2/authorize"), CancellationToken.None)
        );

        // Assert
        error.Message.ShouldContain("ERR_CONNECTION_REFUSED");
    }

    [TestCase("chrome-error://chromewebdata/")]
    [TestCase("http://localhost:5090/signin-oidc")]
    public async Task Navigate_WaitsForClientPage_WhenClientRedirectIsPending(string clientPage)
    {
        // Arrange
        var page = Substitute.For<IPage>();
        var login = new LoginV2(page, new PasswordPacer(TimeProvider.System));
        RaiseNavigationRequest(page, "http://localhost:5090/signin-oidc?code=x&state=y");

        // Act
        var navigation = login.Navigate(new Uri("http://localhost:8080/oauth/v2/authorize"), CancellationToken.None);

        // Assert
        await page.DidNotReceive().GotoAsync(Arg.Any<string>(), Arg.Any<PageGotoOptions>());
        page.MainFrame.Url.Returns(clientPage);
        page.FrameNavigated += Raise.Event<EventHandler<IFrame>>(page, page.MainFrame);
        await navigation;
        await page.Received(1).GotoAsync("http://localhost:8080/oauth/v2/authorize", Arg.Any<PageGotoOptions>());
    }

    [Test]
    public async Task Navigate_DoesNotWait_WhenProviderPageFollowsClientRedirect()
    {
        // Arrange
        var page = Substitute.For<IPage>();
        var login = new LoginV2(page, new PasswordPacer(TimeProvider.System));
        RaiseNavigationRequest(page, "http://localhost:5090/signin-oidc?code=x&state=y");
        RaiseNavigationRequest(page, "http://localhost:8080/ui/v2/login");

        // Act
        await login.Navigate(new Uri("http://localhost:8080/oauth/v2/authorize"), CancellationToken.None);

        // Assert
        await page.Received(1).GotoAsync("http://localhost:8080/oauth/v2/authorize", Arg.Any<PageGotoOptions>());
    }

    [Test]
    public async Task TryRegister_WaitsFromResponse_WhenPostIsSlow()
    {
        await AssertWaitsFromResponse(login =>
            login.TryRegister("test@example.com", "password", "Pat", CancellationToken.None)
        );
    }

    [Test]
    public async Task RequestPasswordReset_WaitsFromResponse_WhenPostIsSlow()
    {
        await AssertWaitsFromResponse(login => login.RequestPasswordReset(CancellationToken.None));
    }

    [Test]
    public async Task TryRegister_Throws_WhenProxyRefusesPasswordStep()
    {
        // Arrange
        var page = Substitute.For<IPage>();
        var response = Substitute.For<IResponse>();
        response.Status.Returns(429);
        page.RunAndWaitForResponseAsync(Arg.Any<Func<Task>>(), Arg.Any<Func<IResponse, bool>>()).Returns(response);
        var login = new LoginV2(page, new PasswordPacer(TimeProvider.System));

        // Act and Assert
        var error = await Should.ThrowAsync<InvalidOperationException>(() =>
            login.TryRegister("test@example.com", "password", "Pat", CancellationToken.None)
        );
        error.Message.ShouldContain("429");
    }

    [Test]
    public async Task TryRegister_ReturnsTrue_WhenCodePageAppears()
    {
        // Arrange
        var page = Substitute.For<IPage>();
        page.GetByTestId("code-text-input").IsVisibleAsync().Returns(true);
        var login = new LoginV2(page, new PasswordPacer(TimeProvider.System));

        // Act
        var isRegistered = await login.TryRegister("test@example.com", "password", "Pat", CancellationToken.None);

        // Assert
        isRegistered.ShouldBeTrue();
    }

    [Test]
    public async Task TryRegister_ReturnsFalse_WhenRegistrationShowsError()
    {
        // Arrange
        var page = Substitute.For<IPage>();
        page.GetByTestId("code-text-input").IsVisibleAsync().Returns(false);
        var login = new LoginV2(page, new PasswordPacer(TimeProvider.System));

        // Act
        var isRegistered = await login.TryRegister("test@example.com", "password", "Pat", CancellationToken.None);

        // Assert
        isRegistered.ShouldBeFalse();
    }

    [Test]
    public async Task WaitForCodePage_NamesPagePath_WhenCodePageDoesNotAppear()
    {
        // Arrange
        var page = Substitute.For<IPage>();
        page.Url.Returns("http://localhost:8080/ui/v2/login/register/password?email=test@example.com");
        page.GetByTestId("code-text-input")
            .WaitForAsync(Arg.Any<LocatorWaitForOptions>())
            .Returns(Task.FromException(new TimeoutException("timeout")));
        var login = new LoginV2(page, new PasswordPacer(TimeProvider.System));

        // Act
        var error = await Should.ThrowAsync<TimeoutException>(() => login.WaitForCodePage(CancellationToken.None));

        // Assert
        error.Message.ShouldContain("/ui/v2/login/register/password");
        error.Message.ShouldNotContain("test@example.com");
    }

    [Test]
    public async Task Navigate_Throws_WhenAnotherPageInterrupts()
    {
        // Arrange
        var page = Substitute.For<IPage>();
        page.GotoAsync(Arg.Any<string>(), Arg.Any<PageGotoOptions>())
            .Returns(_ => Task.FromException<IResponse?>(Interrupted("http://localhost:8080/ui/v2/login")));
        var login = new LoginV2(page, new PasswordPacer(TimeProvider.System));

        // Act
        var error = await Should.ThrowAsync<PlaywrightException>(() =>
            login.Navigate(new Uri("http://localhost:8080/oauth/v2/authorize"), CancellationToken.None)
        );

        // Assert
        error.Message.ShouldContain("interrupted");
    }

    [Test]
    public async Task SubmitPassword_WaitsFromSubmission_WhenFillingIsDelayed()
    {
        await AssertWaitsFromSubmission(login => login.SubmitPassword("password", CancellationToken.None));
    }

    [Test]
    public async Task SubmitPasswordUnpaced_WaitsFromSubmission_WhenFillingIsDelayed()
    {
        await AssertWaitsFromSubmission(login => login.SubmitPasswordUnpaced("password", CancellationToken.None));
    }

    [Test]
    public async Task SetNewPassword_WaitsFromSecondPost_WhenFormSignsInAfterSettingPassword()
    {
        // Arrange
        var clock = new FakeTimeProvider();
        var pacer = new PasswordPacer(clock);
        var page = PasswordResetPage(clock);
        var login = new LoginV2(page, pacer);

        // Act
        await login.SetNewPassword("A1b2C3", "Maple7tree", CancellationToken.None);
        var next = pacer.WaitTurn(CancellationToken.None);

        // Assert
        clock.Advance(TimeSpan.FromSeconds(10));
        next.IsCompleted.ShouldBeFalse();
        clock.Advance(TimeSpan.FromSeconds(1));
        await next;
    }

    [Test]
    public async Task SetNewPassword_ThrowsAndRecordsAttempt_WhenFormDoesNotSignInAfterSettingPassword()
    {
        // Arrange
        var clock = new FakeTimeProvider();
        var pacer = new PasswordPacer(clock);
        var page = PasswordResetPage(clock, posts: 1);
        var login = new LoginV2(page, pacer, TimeSpan.FromMilliseconds(50));

        // Act
        var error = await Should.ThrowAsync<TimeoutException>(() =>
            login.SetNewPassword("A1b2C3", "Maple7tree", CancellationToken.None)
        );
        var next = pacer.WaitTurn(CancellationToken.None);

        // Assert
        error.Message.ShouldContain("sign-in post");
        clock.Advance(TimeSpan.FromSeconds(10));
        next.IsCompleted.ShouldBeFalse();
        clock.Advance(TimeSpan.FromSeconds(1));
        await next;
    }

    private static IPage PasswordResetPage(FakeTimeProvider clock, int posts = 2)
    {
        var page = Substitute.For<IPage>();
        page.GetByTestId(Arg.Any<string>()).Returns(_ => Substitute.For<ILocator>());
        var response = Substitute.For<IResponse>();
        response.Url.Returns("http://localhost:8080/ui/v2/login/password/set");
        response.Request.Method.Returns("POST");
        page.RunAndWaitForResponseAsync(Arg.Any<Func<Task>>(), Arg.Any<Func<IResponse, bool>>())
            .Returns(_ =>
            {
                for (var post = 0; post < posts; post++)
                {
                    clock.Advance(TimeSpan.FromSeconds(2));
                    page.Response += Raise.Event<EventHandler<IResponse>>(page, response);
                }
                return Task.FromResult(response);
            });
        return page;
    }

    private static PlaywrightException Interrupted(string url) =>
        new($"Navigation is interrupted by another navigation to \"{url}\"");

    private static IPage PageFailingAt(params IEnumerable<string> urls)
    {
        var page = Substitute.For<IPage>();
        var frame = Substitute.For<IFrame>();
        page.MainFrame.Returns(frame);
        page.GotoAsync(Arg.Any<string>(), Arg.Any<PageGotoOptions>())
            .Returns(_ =>
            {
                foreach (var url in urls)
                {
                    var request = Substitute.For<IRequest>();
                    request.Url.Returns(url);
                    request.IsNavigationRequest.Returns(true);
                    request.Frame.Returns(frame);
                    page.RequestFailed += Raise.Event<EventHandler<IRequest>>(page, request);
                }
                return Task.FromException<IResponse?>(new PlaywrightException("net::ERR_CONNECTION_REFUSED"));
            });
        return page;
    }

    private static void RaiseNavigationRequest(IPage page, string url)
    {
        var frame = page.MainFrame;
        var request = Substitute.For<IRequest>();
        request.Url.Returns(url);
        request.IsNavigationRequest.Returns(true);
        request.Frame.Returns(frame);
        page.Request += Raise.Event<EventHandler<IRequest>>(page, request);
    }

    private static async Task AssertWaitsFromResponse(Func<LoginV2, Task> submit)
    {
        // Arrange
        var clock = new FakeTimeProvider();
        var pacer = new PasswordPacer(clock);
        var page = Substitute.For<IPage>();
        page.RunAndWaitForResponseAsync(Arg.Any<Func<Task>>(), Arg.Any<Func<IResponse, bool>>())
            .Returns(_ =>
            {
                clock.Advance(TimeSpan.FromSeconds(5));
                return Task.FromResult(Substitute.For<IResponse>());
            });

        // Act
        await submit(new LoginV2(page, pacer));
        var next = pacer.WaitTurn(CancellationToken.None);

        // Assert
        await page.Received(1).RunAndWaitForResponseAsync(Arg.Any<Func<Task>>(), Arg.Any<Func<IResponse, bool>>());
        clock.Advance(TimeSpan.FromSeconds(10));
        next.IsCompleted.ShouldBeFalse();
        clock.Advance(TimeSpan.FromSeconds(1));
        await next;
    }

    private static async Task AssertWaitsFromSubmission(Func<LoginV2, Task<IResponse>> submit)
    {
        // Arrange
        var clock = new FakeTimeProvider();
        var pacer = new PasswordPacer(clock);
        var page = Substitute.For<IPage>();
        var input = Substitute.For<ILocator>();
        page.GetByTestId("password-text-input").Returns(input);
        input
            .FillAsync(Arg.Any<string>())
            .Returns(_ =>
            {
                clock.Advance(TimeSpan.FromSeconds(10));
                return Task.CompletedTask;
            });
        page.RunAndWaitForResponseAsync(Arg.Any<Func<Task>>(), Arg.Any<Func<IResponse, bool>>())
            .Returns(Substitute.For<IResponse>());
        var login = new LoginV2(page, pacer);

        // Act
        await submit(login);
        var next = pacer.WaitTurn(CancellationToken.None);

        // Assert
        clock.Advance(TimeSpan.FromSeconds(1));
        next.IsCompleted.ShouldBeFalse();
        clock.Advance(TimeSpan.FromSeconds(10));
        await next;
    }
}
