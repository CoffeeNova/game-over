using Microsoft.Extensions.Time.Testing;
using Microsoft.Playwright;

namespace GameOver.IdentityProvider.E2ETests.Login;

public sealed class LoginV2Tests
{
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
