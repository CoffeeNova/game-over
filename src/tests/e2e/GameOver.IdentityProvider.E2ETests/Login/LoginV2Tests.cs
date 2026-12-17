using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;

namespace GameOver.IdentityProvider.E2ETests.Login;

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
