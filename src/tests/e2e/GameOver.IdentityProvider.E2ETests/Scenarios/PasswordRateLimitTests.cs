using GameOver.IdentityProvider.E2ETests.Login;

namespace GameOver.IdentityProvider.E2ETests.Scenarios;

public sealed class PasswordRateLimitTests : IdentityProviderTest
{
    [Test]
    public async Task SRV_IDP_02_SubmitPassword_ReturnsTooManyRequests_WhenSecondAttemptIsWithinTenSeconds()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var email = await Accounts.CreateVerifiedParent(Login, Redirects, cancellationToken);
        var session = await NewSession(cancellationToken);
        var login = session.Login;
        var request = await session.StartSignIn(email, cancellationToken);

        // Act
        await login.SubmitRefusedPassword("Wrong7pass", cancellationToken);
        var second = await login.SubmitPasswordUnpaced("Wrong8pass", cancellationToken);

        // Assert
        second.Status.ShouldBe(429);
        await login.SubmitPassword(Accounts.Password, cancellationToken);
        var code = await session.Redirects.WaitForCode(request.State, TimeSpan.FromSeconds(30), cancellationToken);
        code.ShouldNotBeNullOrWhiteSpace();
    }
}
