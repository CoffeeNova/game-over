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
        var email = await Accounts.CreateVerifiedParent(
            new LoginV2(Page, E2EStack.Pacer),
            Redirects,
            cancellationToken
        );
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
        var request = E2EStack.Oidc.CreateAuthorization();
        await session.Login.Open(request, cancellationToken);
        await session.Login.EnterLoginName(email, cancellationToken);
        await session.Login.SubmitPassword("Maple7tree", cancellationToken);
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
        var redirected = await session.Redirects.ReceivesCode(
            request.State,
            TimeSpan.FromSeconds(5),
            cancellationToken
        );
        redirected.ShouldBeFalse();
        var state = await session.Login.ReadState(cancellationToken);
        state.Path.ShouldBe("/ui/v2/login/accounts");
        await session.Login.ChooseAccount(email, cancellationToken);
        var onPasswordPage = await session.Login.IsOnPasswordPage(cancellationToken);
        onPasswordPage.ShouldBeTrue();
        redirected = await session.Redirects.ReceivesCode(request.State, TimeSpan.FromSeconds(2), cancellationToken);
        redirected.ShouldBeFalse();
    }
}
