using GameOver.IdentityProvider.E2ETests.Login;
using GameOver.IdentityProvider.E2ETests.Oidc;
using Microsoft.Playwright;

namespace GameOver.IdentityProvider.E2ETests.Scenarios;

internal sealed class BrowserSession : IAsyncDisposable
{
    private bool _disposed;

    private BrowserSession(IBrowserContext context, IPage page, RedirectCapture redirects, PasswordPacer pacer)
    {
        Context = context;
        Redirects = redirects;
        Login = new LoginV2(page, pacer);
    }

    public IBrowserContext Context { get; }
    public RedirectCapture Redirects { get; }
    public LoginV2 Login { get; }

    public static async Task<BrowserSession> Open(
        IBrowser browser,
        PasswordPacer pacer,
        CancellationToken cancellationToken
    )
    {
        var context = await browser.NewContextAsync();
        RedirectCapture? redirects = null;
        var opened = false;
        try
        {
            redirects = await RedirectCapture.Create(context, cancellationToken);
            var page = await context.NewPageAsync();
            opened = true;
            return new BrowserSession(context, page, redirects, pacer);
        }
        finally
        {
            if (!opened)
            {
                redirects?.Dispose();
                await context.CloseAsync();
            }
        }
    }

    public async Task<AuthorizationRequest> StartSignIn(string email, CancellationToken cancellationToken)
    {
        var request = E2EStack.Oidc.CreateAuthorization();
        await Login.Open(request, cancellationToken);
        await Login.EnterLoginName(email, cancellationToken);
        return request;
    }

    public async Task<string> CompleteSignIn(AuthorizationRequest request, CancellationToken cancellationToken)
    {
        await Login.SubmitPassword(Accounts.Password, cancellationToken);
        var code = await Redirects.WaitForCode(request.State, RedirectCapture.CodeTimeout, cancellationToken);
        code.ShouldNotBeNullOrWhiteSpace();
        return code;
    }

    public async Task AssertNoAuthorizationCode(
        AuthorizationRequest request,
        TimeSpan wait,
        CancellationToken cancellationToken
    )
    {
        var redirected = await Redirects.ReceivesCode(request.State, wait, cancellationToken);
        redirected.ShouldBeFalse();
    }

    public async Task AssertSignInStopped(
        AuthorizationRequest request,
        TimeSpan wait,
        CancellationToken cancellationToken
    )
    {
        var onCodePage = await Login.IsOnCodePage(cancellationToken);
        onCodePage.ShouldBeFalse();
        await AssertNoAuthorizationCode(request, wait, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;
        _disposed = true;
        try
        {
            await Context.CloseAsync();
        }
        finally
        {
            Redirects.Dispose();
        }
    }
}
