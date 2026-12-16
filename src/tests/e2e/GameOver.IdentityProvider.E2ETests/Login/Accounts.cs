using GameOver.IdentityProvider.E2ETests.Mail;
using GameOver.IdentityProvider.E2ETests.Scenarios;

namespace GameOver.IdentityProvider.E2ETests.Login;

internal static class Accounts
{
    public static async Task<string> CreateVerifiedParent(
        LoginV2 login,
        RedirectCapture redirects,
        CancellationToken cancellationToken
    )
    {
        var email = $"e2e-{Guid.NewGuid():N}@example.com";
        var request = E2EStack.Oidc.CreateAuthorization();
        await login.Open(request, cancellationToken);
        await login.Register(email, "Maple7tree", cancellationToken);
        var message = await E2EStack.Mail.WaitForMessage(email, cancellationToken);
        await login.EnterCode(Mailpit.ExtractCode(message.Text), cancellationToken);
        await redirects.WaitForCode(request.State, TimeSpan.FromSeconds(30), cancellationToken);
        return email;
    }
}
