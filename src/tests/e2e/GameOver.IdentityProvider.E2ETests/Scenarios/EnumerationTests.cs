using GameOver.IdentityProvider.E2ETests.Login;

namespace GameOver.IdentityProvider.E2ETests.Scenarios;

public sealed class EnumerationTests : IdentityProviderTest
{
    [Test]
    public async Task SRV_SIG_01_SubmitPassword_ShowsSamePage_WhenPasswordIsWrongOrEmailIsUnknown()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var email = await Accounts.CreateVerifiedParent(
            new LoginV2(Page, E2EStack.Pacer),
            Redirects,
            cancellationToken
        );

        // Act
        var existing = await WrongPassword(email, "Wrong7pass", cancellationToken);
        var unknown = await WrongPassword(NewEmail(), "Wrong8pass", cancellationToken);

        // Assert
        existing.Status.ShouldNotBe(429);
        unknown.Status.ShouldNotBe(429);
        existing.State.Path.ShouldBe("/ui/v2/login/password");
        existing.State.ErrorText.ShouldNotBeNullOrWhiteSpace();
        unknown.State.Path.ShouldBe(existing.State.Path);
        unknown.State.ErrorText.ShouldBe(existing.State.ErrorText);
        unknown.State.VisibleTestIds.ShouldBe(existing.State.VisibleTestIds);
        existing.Redirected.ShouldBeFalse();
        unknown.Redirected.ShouldBeFalse();
    }

    [Test]
    public async Task SRV_SIG_02_Register_ShowsRefusal_WhenEmailAlreadyExists()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var email = await Accounts.CreateVerifiedParent(
            new LoginV2(Page, E2EStack.Pacer),
            Redirects,
            cancellationToken
        );
        var before = await E2EStack.Mail.Count(email, cancellationToken);

        // Act
        await AssertRegistrationRefused(email, cancellationToken);

        // Assert
        var after = await E2EStack.Mail.Count(email, cancellationToken);
        after.ShouldBe(before);
        await AssertOwnerCanSignIn(email, cancellationToken);
    }

    private async Task<PasswordObservation> WrongPassword(
        string email,
        string password,
        CancellationToken cancellationToken
    )
    {
        var session = await NewSession(cancellationToken);
        var request = E2EStack.Oidc.CreateAuthorization();
        await session.Login.Open(request, cancellationToken);
        await session.Login.EnterLoginName(email, cancellationToken);
        var response = await session.Login.SubmitPassword(password, cancellationToken);
        await session.Login.ErrorText(cancellationToken);
        var state = await session.Login.ReadState(cancellationToken);
        var redirected = await session.Redirects.ReceivesCode(
            request.State,
            TimeSpan.FromSeconds(5),
            cancellationToken
        );
        return new PasswordObservation(response.Status, state, redirected);
    }

    private async Task AssertRegistrationRefused(string email, CancellationToken cancellationToken)
    {
        var session = await NewSession(cancellationToken);
        var request = E2EStack.Oidc.CreateAuthorization();
        await session.Login.Open(request, cancellationToken);
        var error = await session.Login.RegisterExpectingRefusal(email, "Other9pass", cancellationToken);
        var state = await session.Login.ReadState(cancellationToken);
        error.ShouldNotBeNullOrWhiteSpace();
        state.Path.ShouldBe("/ui/v2/login/register/password");
        var onCodePage = await session.Login.IsOnCodePage(cancellationToken);
        onCodePage.ShouldBeFalse();
        var redirected = await session.Redirects.ReceivesCode(
            request.State,
            TimeSpan.FromSeconds(5),
            cancellationToken
        );
        redirected.ShouldBeFalse();
    }

    private async Task AssertOwnerCanSignIn(string email, CancellationToken cancellationToken)
    {
        var session = await NewSession(cancellationToken);
        var request = E2EStack.Oidc.CreateAuthorization();
        await session.Login.Open(request, cancellationToken);
        await session.Login.EnterLoginName(email, cancellationToken);
        await session.Login.SubmitPassword("Maple7tree", cancellationToken);
        var code = await session.Redirects.WaitForCode(request.State, TimeSpan.FromSeconds(30), cancellationToken);
        code.ShouldNotBeNullOrWhiteSpace();
    }

    private sealed record PasswordObservation(int Status, LoginPageState State, bool Redirected);
}
