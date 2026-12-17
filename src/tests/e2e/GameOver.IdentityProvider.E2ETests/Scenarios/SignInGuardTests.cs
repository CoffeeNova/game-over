using GameOver.IdentityProvider.E2ETests.Login;

namespace GameOver.IdentityProvider.E2ETests.Scenarios;

public sealed class SignInGuardTests : IdentityProviderTest
{
    [Test]
    public async Task SRV_SIG_03_SubmitPassword_AsksForCode_WhenEmailIsUnverified()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var email = NewEmail();
        var registration = await NewSession(cancellationToken);
        await Accounts.RegisterUnverified(
            registration.Login,
            email,
            "Maple7tree",
            LoginV2.DefaultFirstName,
            cancellationToken
        );
        var session = await NewSession(cancellationToken);
        var request = E2EStack.Oidc.CreateAuthorization();

        // Act
        await session.Login.Open(request, cancellationToken);
        await session.Login.EnterLoginName(email, cancellationToken);
        var response = await session.Login.SubmitPassword("Maple7tree", cancellationToken);

        // Assert
        response.Status.ShouldNotBe(429);
        await session.Page.GetByTestId("code-text-input").WaitForAsync();
        var onCodePage = await session.Login.IsOnCodePage(cancellationToken);
        onCodePage.ShouldBeTrue();
        var redirected = await session.Redirects.ReceivesCode(
            request.State,
            TimeSpan.FromSeconds(10),
            cancellationToken
        );
        redirected.ShouldBeFalse();
    }

    [Test]
    [CancelAfter(360000)]
    public async Task SRV_SIG_04_SubmitPassword_ContinuesSignIn_WhenTenWrongPasswordsPreceded()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var email = await Accounts.CreateVerifiedParent(
            new LoginV2(Page, E2EStack.Pacer),
            Redirects,
            cancellationToken
        );
        var session = await NewSession(cancellationToken);
        var request = E2EStack.Oidc.CreateAuthorization();
        await session.Login.Open(request, cancellationToken);
        await session.Login.EnterLoginName(email, cancellationToken);

        // Act
        await SubmitWrongPasswords(session.Login, cancellationToken);
        await session.Login.SubmitPassword("Maple7tree", cancellationToken);

        // Assert
        var code = await session.Redirects.WaitForCode(request.State, TimeSpan.FromSeconds(30), cancellationToken);
        code.ShouldNotBeNullOrWhiteSpace();
    }

    private static async Task SubmitWrongPasswords(LoginV2 login, CancellationToken cancellationToken)
    {
        for (var index = 0; index < 10; index++)
        {
            var response = await login.SubmitPassword($"Wrong{index}pass", cancellationToken);
            response.Status.ShouldNotBe(429);
            var error = await login.ErrorText(cancellationToken);
            error.ShouldNotBeNullOrWhiteSpace();
        }
    }
}
