using System.Text.Json;
using GameOver.IdentityProvider.E2ETests.Login;
using GameOver.IdentityProvider.E2ETests.Mail;

namespace GameOver.IdentityProvider.E2ETests.Scenarios;

public sealed class PreHijackingTests : IdentityProviderTest
{
    private const string StrangerPassword = "Stranger9pass";
    private const string StrangerFirstName = "Squatter";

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
        info.GetProperty("given_name").GetString().ShouldBe(StrangerFirstName);
        await AssertStrangerPasswordRefused(email, cancellationToken);
    }

    private async Task RegisterAsStranger(string email, CancellationToken cancellationToken)
    {
        var session = await NewSession(cancellationToken);
        await Accounts.RegisterUnverified(session.Login, email, StrangerPassword, StrangerFirstName, cancellationToken);
        await E2EStack.Mail.WaitForMessage(email, cancellationToken);
    }

    private async Task ResetAsOwner(string email, CancellationToken cancellationToken)
    {
        var session = await NewSession(cancellationToken);
        await session.StartSignIn(email, cancellationToken);
        var known = await E2EStack.Mail.Count(email, cancellationToken);
        await session.Login.RequestPasswordReset(cancellationToken);
        var reset = await E2EStack.Mail.WaitForNewMessage(email, known, cancellationToken);
        await session.Login.SetNewPassword(Mailpit.ExtractCode(reset.Text), Accounts.Password, cancellationToken);
        await E2EStack.Mail.WaitForNewMessage(email, known + 1, cancellationToken);
    }

    private async Task<JsonElement> SignInAsOwnerWithCode(string email, CancellationToken cancellationToken)
    {
        var session = await NewSession(cancellationToken);
        var request = await session.StartSignIn(email, cancellationToken);
        var known = await E2EStack.Mail.Count(email, cancellationToken);
        var response = await session.Login.SubmitPassword(Accounts.Password, cancellationToken);
        response.Status.ShouldNotBe(429);
        await session.Login.WaitForCodePage(cancellationToken);
        var verify = await E2EStack.Mail.WaitForNewMessage(email, known, cancellationToken);
        await session.Login.EnterCode(Mailpit.ExtractCode(verify.Text), cancellationToken);
        var code = await session.Redirects.WaitForCode(request.State, RedirectCapture.CodeTimeout, cancellationToken);
        var tokens = await E2EStack.Oidc.ExchangeCode(code, request, cancellationToken);
        return await E2EStack.Oidc.GetUserInfo(tokens.AccessToken, cancellationToken);
    }

    private async Task AssertStrangerPasswordRefused(string email, CancellationToken cancellationToken)
    {
        var session = await NewSession(cancellationToken);
        var request = await session.StartSignIn(email, cancellationToken);
        await session.Login.SubmitRefusedPassword(StrangerPassword, cancellationToken);
        await session.AssertSignInStopped(request, TimeSpan.FromSeconds(5), cancellationToken);
    }
}
