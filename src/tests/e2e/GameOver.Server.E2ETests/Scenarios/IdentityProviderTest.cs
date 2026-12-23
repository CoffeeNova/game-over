using GameOver.Server.E2ETests.Login;

namespace GameOver.Server.E2ETests.Scenarios;

public abstract class IdentityProviderTest
{
    private readonly List<BrowserSession> _sessions = [];
    private BrowserSession? _session;

    [SetUp]
    public async Task SetUp()
    {
        E2EStack.Require();
        _session = await NewSession(TestContext.CurrentContext.CancellationToken);
    }

    [TearDown]
    public async Task TearDown()
    {
        List<BrowserSession> sessions = [.. _sessions];
        _sessions.Clear();
        _session = null;
        await Cleanup.DisposeAll(sessions);
    }

    private protected RedirectCapture Redirects => Session.Redirects;
    private protected LoginV2 Login => Session.Login;
    private BrowserSession Session =>
        _session ?? throw new InvalidOperationException("Browser session is unavailable.");

    private protected async Task<BrowserSession> NewSession(CancellationToken cancellationToken)
    {
        var session = await BrowserSession.Open(E2EStack.Browser, E2EStack.Pacer, cancellationToken);
        _sessions.Add(session);
        return session;
    }

    private protected static string NewEmail() => $"e2e-{Guid.NewGuid():N}@example.com";
}
