using GameOver.IdentityProvider.E2ETests.Login;

namespace GameOver.IdentityProvider.E2ETests.Scenarios;

public sealed class PasswordRateLimitTests : IdentityProviderTest
{
    [Test]
    public async Task SRV_IDP_02_SubmitPassword_ReturnsTooManyRequests_WhenSecondAttemptIsWithinTenSeconds()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var registration = new LoginV2(Page, E2EStack.Pacer);
        var email = await Accounts.CreateVerifiedParent(registration, Redirects, cancellationToken);
        var context = await E2EStack.Browser.NewContextAsync();
        try
        {
            using var redirects = await RedirectCapture.Create(context, cancellationToken);
            var page = await context.NewPageAsync();
            var login = new LoginV2(page, E2EStack.Pacer);
            var request = E2EStack.Oidc.CreateAuthorization();
            await login.Open(request, cancellationToken);
            await login.EnterLoginName(email, cancellationToken);

            // Act
            var first = await login.SubmitPassword("Wrong7pass", cancellationToken);

            // Assert
            first.Status.ShouldNotBe(429);
            var error = await login.ErrorText(cancellationToken);
            error.ShouldNotBeNullOrWhiteSpace();
            var second = await login.SubmitPasswordUnpaced("Wrong8pass", cancellationToken);
            second.Status.ShouldBe(429);
            await login.SubmitPassword("Maple7tree", cancellationToken);
            var code = await redirects.WaitForCode(request.State, TimeSpan.FromSeconds(30), cancellationToken);
            code.ShouldNotBeNullOrWhiteSpace();
        }
        finally
        {
            await context.CloseAsync();
        }
    }
}
