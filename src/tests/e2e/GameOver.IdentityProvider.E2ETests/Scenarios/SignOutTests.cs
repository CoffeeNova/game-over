using GameOver.IdentityProvider.E2ETests.Login;
using GameOver.IdentityProvider.E2ETests.Oidc;

namespace GameOver.IdentityProvider.E2ETests.Scenarios;

public sealed class SignOutTests : IdentityProviderTest
{
    [Test]
    public async Task SRV_SIG_06_SignIn_AsksForPassword_WhenProviderSessionEnded()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var email = await Accounts.CreateVerifiedParent(Login, Redirects, cancellationToken);
        var session = await NewSession(cancellationToken);
        var tokens = await SignIn(session, email, cancellationToken);
        await AssertSessionReused(session, cancellationToken);

        // Act
        await session.Login.Navigate(E2EStack.Oidc.CreateEndSession(tokens.IdToken), cancellationToken);
        await session.Redirects.WaitForPostLogout(TimeSpan.FromSeconds(10), cancellationToken);

        // Assert
        await AssertPasswordRequired(session, email, cancellationToken);
    }

    private static async Task<TokenResponse> SignIn(
        BrowserSession session,
        string email,
        CancellationToken cancellationToken
    )
    {
        var request = await session.StartSignIn(email, cancellationToken);
        await session.Login.SubmitPassword(Accounts.Password, cancellationToken);
        var code = await session.Redirects.WaitForCode(request.State, TimeSpan.FromSeconds(30), cancellationToken);
        return await E2EStack.Oidc.ExchangeCode(code, request, cancellationToken);
    }

    private static async Task AssertSessionReused(BrowserSession session, CancellationToken cancellationToken)
    {
        var request = E2EStack.Oidc.CreateAuthorization();
        await session.Login.Open(request, cancellationToken);
        var code = await session.Redirects.WaitForCode(request.State, TimeSpan.FromSeconds(10), cancellationToken);
        code.ShouldNotBeNullOrWhiteSpace();
    }

    private static async Task AssertPasswordRequired(
        BrowserSession session,
        string email,
        CancellationToken cancellationToken
    )
    {
        var request = E2EStack.Oidc.CreateAuthorization();
        await session.Login.Open(request, cancellationToken);
        await session.AssertNoRedirect(request, TimeSpan.FromSeconds(5), cancellationToken);
        var state = await session.Login.ReadState(cancellationToken);
        state.Path.ShouldBe("/ui/v2/login/accounts");
        await session.Login.ChooseAccount(email, cancellationToken);
        var passwordState = await session.Login.ReadState(cancellationToken);
        passwordState.Path.ShouldBe("/ui/v2/login/password");
        await session.AssertNoRedirect(request, TimeSpan.FromSeconds(2), cancellationToken);
    }
}
