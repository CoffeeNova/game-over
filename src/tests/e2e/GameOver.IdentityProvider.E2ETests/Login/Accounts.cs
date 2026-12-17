using GameOver.IdentityProvider.E2ETests.Mail;
using GameOver.IdentityProvider.E2ETests.Oidc;
using GameOver.IdentityProvider.E2ETests.Scenarios;

namespace GameOver.IdentityProvider.E2ETests.Login;

internal static class Accounts
{
    internal const string Password = "Maple7tree";

    public static async Task<string> CreateVerifiedParent(
        LoginV2 login,
        RedirectCapture redirects,
        CancellationToken cancellationToken
    )
    {
        var email = $"e2e-{Guid.NewGuid():N}@example.com";
        var request = await RegisterUnverified(login, email, Password, LoginV2.DefaultFirstName, cancellationToken);
        var message = await E2EStack.Mail.WaitForMessage(email, cancellationToken);
        await login.EnterCode(Mailpit.ExtractCode(message.Text), cancellationToken);
        await redirects.WaitForCode(request.State, RedirectCapture.CodeTimeout, cancellationToken);
        return email;
    }

    public static async Task<AuthorizationRequest> RegisterUnverified(
        LoginV2 login,
        string email,
        string password,
        string firstName,
        CancellationToken cancellationToken
    )
    {
        var request = E2EStack.Oidc.CreateAuthorization();
        await login.Open(request, cancellationToken);
        await login.Register(email, password, firstName, cancellationToken);
        return request;
    }
}
