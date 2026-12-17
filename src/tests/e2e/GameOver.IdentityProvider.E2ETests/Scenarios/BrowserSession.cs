using GameOver.IdentityProvider.E2ETests.Login;
using Microsoft.Playwright;

namespace GameOver.IdentityProvider.E2ETests.Scenarios;

internal sealed class BrowserSession : IAsyncDisposable
{
    private bool _disposed;

    private BrowserSession(IBrowserContext context, IPage page, RedirectCapture redirects, PasswordPacer pacer)
    {
        Context = context;
        Page = page;
        Redirects = redirects;
        Login = new LoginV2(page, pacer);
    }

    public IBrowserContext Context { get; }
    public IPage Page { get; }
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

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;
        _disposed = true;
        await Context.CloseAsync();
        Redirects.Dispose();
    }
}
