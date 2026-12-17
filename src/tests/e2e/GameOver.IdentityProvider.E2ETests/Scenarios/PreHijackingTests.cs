using System.Text.Json;
using GameOver.IdentityProvider.E2ETests.Login;
using GameOver.IdentityProvider.E2ETests.Mail;

namespace GameOver.IdentityProvider.E2ETests.Scenarios;

public sealed class PreHijackingTests : IdentityProviderTest
{
    [Test]
    [CancelAfter(300000)]
    public async Task SRV_SIG_05_ResetPassword_RecoversEmail_WhenStrangerRegisteredItFirst()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var email = NewEmail();
        await RegisterAsStranger(email, cancellationToken);

        // Act
        await ResetAsOwner(email, cancellationToken);
        var info = await SignInAsOwnerWithCode(email, cancellationToken);

        // Assert
        info.GetProperty("email_verified").GetBoolean().ShouldBeTrue();
        info.GetProperty("given_name").GetString().ShouldBe("Squatter");
        await AssertStrangerPasswordRefused(email, cancellationToken);
    }

    private async Task RegisterAsStranger(string email, CancellationToken cancellationToken)
    {
        await using var session = await NewSession(cancellationToken);
        await Accounts.RegisterUnverified(session.Login, email, "Stranger9pass", "Squatter", cancellationToken);
        await E2EStack.Mail.WaitForMessage(email, cancellationToken);
    }

    private async Task ResetAsOwner(string email, CancellationToken cancellationToken)
    {
        await using var session = await NewSession(cancellationToken);
        var request = E2EStack.Oidc.CreateAuthorization();
        await session.Login.Open(request, cancellationToken);
        await session.Login.EnterLoginName(email, cancellationToken);
        var known = await E2EStack.Mail.Count(email, cancellationToken);
        await session.Login.RequestPasswordReset(cancellationToken);
        var reset = await E2EStack.Mail.WaitForMessageAfter(email, known, cancellationToken);
        await session.Login.SetNewPassword(Mailpit.ExtractCode(reset.Text), "Maple7tree", cancellationToken);
        await E2EStack.Mail.WaitForMessageAfter(email, known + 1, cancellationToken);
    }

    private async Task<JsonElement> SignInAsOwnerWithCode(string email, CancellationToken cancellationToken)
    {
        await using var session = await NewSession(cancellationToken);
        var request = E2EStack.Oidc.CreateAuthorization();
        await session.Login.Open(request, cancellationToken);
        await session.Login.EnterLoginName(email, cancellationToken);
        var known = await E2EStack.Mail.Count(email, cancellationToken);
        var response = await session.Login.SubmitPassword("Maple7tree", cancellationToken);
        response.Status.ShouldNotBe(429);
        await session.Page.GetByTestId("code-text-input").WaitForAsync();
        var verify = await E2EStack.Mail.WaitForMessageAfter(email, known, cancellationToken);
        await session.Login.EnterCode(Mailpit.ExtractCode(verify.Text), cancellationToken);
        var code = await session.Redirects.WaitForCode(request.State, TimeSpan.FromSeconds(30), cancellationToken);
        var tokens = await E2EStack.Oidc.ExchangeCode(code, request, cancellationToken);
        return await E2EStack.Oidc.GetUserInfo(tokens.AccessToken, cancellationToken);
    }

    private async Task AssertStrangerPasswordRefused(string email, CancellationToken cancellationToken)
    {
        await using var session = await NewSession(cancellationToken);
        var request = E2EStack.Oidc.CreateAuthorization();
        await session.Login.Open(request, cancellationToken);
        await session.Login.EnterLoginName(email, cancellationToken);
        var response = await session.Login.SubmitPassword("Stranger9pass", cancellationToken);
        response.Status.ShouldNotBe(429);
        var error = await session.Login.ErrorText(cancellationToken);
        error.ShouldNotBeNullOrWhiteSpace();
        var onCodePage = await session.Login.IsOnCodePage(cancellationToken);
        onCodePage.ShouldBeFalse();
        var redirected = await session.Redirects.ReceivesCode(
            request.State,
            TimeSpan.FromSeconds(5),
            cancellationToken
        );
        redirected.ShouldBeFalse();
    }
}
