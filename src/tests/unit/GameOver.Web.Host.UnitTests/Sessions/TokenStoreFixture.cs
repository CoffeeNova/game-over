using GameOver.Web.Host.Provider;
using GameOver.Web.Host.Sessions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Web.Host.UnitTests.Sessions;

// A SessionTokenStore over a substituted provider and a clock that the test moves.
internal sealed class TokenStoreFixture : IDisposable
{
    public TokenStoreFixture()
    {
        Store = new SessionTokenStore(Provider, Clock, new FakeLogger<SessionTokenStore>(Logs));
    }

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero));

    public IProviderTokenClient Provider { get; } = Substitute.For<IProviderTokenClient>();

    public FakeLogCollector Logs { get; } = new();

    public SessionTokenStore Store { get; }

    // Tokens called "A" have the refresh token "refresh-A".
    public SessionTokens Tokens(string name, TimeSpan lifetime) =>
        new($"access-{name}", $"refresh-{name}", $"id-{name}", Clock.GetUtcNow() + lifetime);

    public PanelSession Session(string name, TimeSpan lifetime, string id = "session-1") =>
        new(id, $"subject-{id}", Tokens(name, lifetime));

    public void Renews(string name, RenewalResult result) =>
        Provider.Renew(HasName(name), Arg.Any<string>()).Returns(result);

    // The renewal runs until the test completes the returned source.
    public TaskCompletionSource<RenewalResult> HoldsRenewal(string name)
    {
        TaskCompletionSource<RenewalResult> renewal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Provider.Renew(HasName(name), Arg.Any<string>()).Returns(renewal.Task);
        return renewal;
    }

    public Task<CurrentTokensResult> GetCurrent(PanelSession session) =>
        Store.GetCurrent(session, CancellationToken.None);

    public int Renewals => Provider.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(Provider.Renew));

    public void Dispose() => Store.Dispose();

    private static SessionTokens HasName(string name) =>
        Arg.Is<SessionTokens>(tokens => tokens.RefreshToken == $"refresh-{name}");
}
