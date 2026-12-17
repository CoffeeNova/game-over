using GameOver.IdentityProvider.E2ETests.Login;

namespace GameOver.IdentityProvider.E2ETests.Scenarios;

public abstract class IdentityProviderTest
{
    private readonly List<BrowserSession> _sessions = [];
    private BrowserSession? _session;

    [SetUp]
    public async Task SetUp()
    {
        if (E2EStack.UnavailableReason is { } reason)
            Assert.Inconclusive(reason);
        _session = await NewSession(TestContext.CurrentContext.CancellationToken);
    }

    [TearDown]
    public async Task TearDown()
    {
        List<Exception> failures = [];
        foreach (var session in _sessions)
        {
            try
            {
                await session.DisposeAsync();
            }
            catch (Exception exception)
            {
                failures.Add(exception);
            }
        }
        _sessions.Clear();
        _session = null;
        if (failures.Count > 0)
            throw new AggregateException(failures);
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
