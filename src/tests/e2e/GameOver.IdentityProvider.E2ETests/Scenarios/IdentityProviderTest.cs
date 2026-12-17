using GameOver.IdentityProvider.E2ETests.Login;
using Microsoft.Playwright;

namespace GameOver.IdentityProvider.E2ETests.Scenarios;

public abstract class IdentityProviderTest
{
    private readonly List<BrowserSession> _sessions = [];
    private IBrowserContext? _context;
    private IPage? _page;
    private RedirectCapture? _redirects;

    private protected IBrowserContext Context =>
        _context ?? throw new InvalidOperationException("Browser context is unavailable.");
    private protected IPage Page => _page ?? throw new InvalidOperationException("Browser page is unavailable.");
    private protected RedirectCapture Redirects =>
        _redirects ?? throw new InvalidOperationException("Redirect capture is unavailable.");

    [SetUp]
    public async Task SetUp()
    {
        if (E2EStack.UnavailableReason is { } reason)
            Assert.Inconclusive(reason);
        _context = await E2EStack.Browser.NewContextAsync();
        _redirects = await RedirectCapture.Create(_context, TestContext.CurrentContext.CancellationToken);
        _page = await _context.NewPageAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        foreach (var session in _sessions)
            await session.DisposeAsync();
        if (_context is not null)
            await _context.CloseAsync();
        _redirects?.Dispose();
    }

    private protected async Task<BrowserSession> NewSession(CancellationToken cancellationToken)
    {
        var session = await BrowserSession.Open(E2EStack.Browser, E2EStack.Pacer, cancellationToken);
        _sessions.Add(session);
        return session;
    }

    private protected static string NewEmail() => $"e2e-{Guid.NewGuid():N}@example.com";
}
