using GameOver.Server.E2ETests.Login;
using GameOver.Server.E2ETests.Oidc;
using GameOver.Server.E2ETests.Scenarios;

namespace GameOver.Server.E2ETests.Parents;

// The browser session stays open: a new authorization in it returns a code without a password step.
internal sealed class ParentSession : IAsyncDisposable
{
    private readonly BrowserSession _browser;
    private readonly RenewedToken _token;

    private ParentSession(BrowserSession browser, SignedUpParent parent, string userId)
    {
        _browser = browser;
        _token = new RenewedToken(parent.AccessToken, TimeProvider.System, SignInAgain);
        Email = parent.Email;
        UserId = userId;
    }

    public string Email { get; set; }
    public string UserId { get; }

    public static async Task<ParentSession> SignUp(string firstName, CancellationToken cancellationToken)
    {
        var browser = await BrowserSession.Open(E2EStack.Browser, E2EStack.Pacer, cancellationToken);
        try
        {
            var parent = await Accounts.SignUp(browser.Login, browser.Redirects, firstName, cancellationToken);
            var info = await E2EStack.Oidc.GetUserInfo(parent.AccessToken, cancellationToken);
            return new ParentSession(browser, parent, info.GetProperty("sub").GetString()!);
        }
        catch
        {
            await browser.DisposeAsync();
            throw;
        }
    }

    public Task<string> AccessToken(CancellationToken cancellationToken) => _token.Get(cancellationToken);

    public async Task<string> RenewAccessToken(CancellationToken cancellationToken)
    {
        var token = await SignInAgain(cancellationToken);
        _token.Replace(token);
        return token;
    }

    public Task<string> NewAccessToken(
        OidcClientCredentials client,
        IReadOnlyList<string> scopes,
        CancellationToken cancellationToken
    ) => Authorize(E2EStack.Oidc.CreateAuthorization(client, scopes), cancellationToken);

    public ValueTask DisposeAsync() => _browser.DisposeAsync();

    private Task<string> SignInAgain(CancellationToken cancellationToken) =>
        Authorize(E2EStack.Oidc.CreateAuthorization(), cancellationToken);

    private async Task<string> Authorize(AuthorizationRequest request, CancellationToken cancellationToken)
    {
        await _browser.Login.Open(request, cancellationToken);
        var code = await _browser.Redirects.WaitForCode(request.State, RedirectCapture.CodeTimeout, cancellationToken);
        var tokens = await E2EStack.Oidc.ExchangeCode(code, request, cancellationToken);
        return tokens.AccessToken;
    }
}
