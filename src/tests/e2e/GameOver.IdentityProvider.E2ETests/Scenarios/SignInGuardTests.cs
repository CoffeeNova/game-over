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
        await Accounts.RegisterUnverified(Login, email, Accounts.Password, LoginV2.DefaultFirstName, cancellationToken);
        var session = await NewSession(cancellationToken);
        var request = await session.StartSignIn(email, cancellationToken);

        // Act
        var response = await session.Login.SubmitPassword(Accounts.Password, cancellationToken);

        // Assert
        response.Status.ShouldNotBe(429);
        await session.Login.WaitForCodePage(cancellationToken);
        await session.AssertNoRedirect(request, TimeSpan.FromSeconds(10), cancellationToken);
    }

    [Test]
    [CancelAfter(360000)]
    public async Task SRV_SIG_04_SubmitPassword_ContinuesSignIn_WhenTenWrongPasswordsPreceded()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var email = await Accounts.CreateVerifiedParent(Login, Redirects, cancellationToken);
        var session = await NewSession(cancellationToken);
        var request = await session.StartSignIn(email, cancellationToken);

        // Act
        for (var index = 0; index < 10; index++)
            await session.Login.SubmitRefusedPassword($"Wrong{index}pass", cancellationToken);
        await session.Login.SubmitPassword(Accounts.Password, cancellationToken);

        // Assert
        var code = await session.Redirects.WaitForCode(request.State, TimeSpan.FromSeconds(30), cancellationToken);
        code.ShouldNotBeNullOrWhiteSpace();
    }
}
