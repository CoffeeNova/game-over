using GameOver.Server.E2ETests.Login;

namespace GameOver.Server.E2ETests.Scenarios;

public sealed class RegistrationTests : IdentityProviderTest
{
    [Test]
    public async Task SRV_IDP_01_SignIn_AsksForEmailedCode_WhenAccountIsNew()
    {
        // Arrange
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
        var login = Login;
        var request = E2EStack.Oidc.CreateAuthorization();
        var email = NewEmail();

        // Act
        await login.Open(request, cancellationToken);
        await login.Register(email, Accounts.Password, cancellationToken);

        // Assert
        var onCodePage = await login.IsOnCodePage(cancellationToken);
        onCodePage.ShouldBeTrue();
        Redirects.HasRedirect.ShouldBeFalse();
        var message = await E2EStack.Mail.WaitForMessage(email, cancellationToken);
        var messageCount = await E2EStack.Mail.Count(email, cancellationToken);
        messageCount.ShouldBe(1);
        await login.EnterCode("WRONG1", cancellationToken);
        var errorText = await login.ErrorText(cancellationToken);
        errorText.ShouldNotBeNullOrWhiteSpace();
        var stillOnCodePage = await login.IsOnCodePage(cancellationToken);
        stillOnCodePage.ShouldBeTrue();
        Redirects.HasRedirect.ShouldBeFalse();
        await login.EnterCode(Mail.Mailpit.ExtractCode(message.Text), cancellationToken);
        var code = await Redirects.WaitForCode(request.State, RedirectCapture.CodeTimeout, cancellationToken);
        code.ShouldNotBeNullOrWhiteSpace();
        var tokens = await E2EStack.Oidc.ExchangeCode(code, request, cancellationToken);
        tokens.AccessToken.ShouldNotBeNullOrWhiteSpace();
        var info = await E2EStack.Oidc.GetUserInfo(tokens.AccessToken, cancellationToken);
        var isSameEmail = info.GetProperty("email").GetString() == email;
        isSameEmail.ShouldBeTrue("The userinfo must hold the registered email.");
        info.GetProperty("email_verified").GetBoolean().ShouldBeTrue();
    }
}
