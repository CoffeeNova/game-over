using GameOver.Web.Host.Provider;
using GameOver.Web.Host.Sessions;
using Microsoft.Extensions.Logging;

namespace GameOver.Web.Host.UnitTests.Sessions;

public sealed class SessionTokenStoreTests
{
    private TokenStoreFixture _fixture;

    private static readonly TimeSpan _fresh = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan _expiring = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan _moment = TimeSpan.FromSeconds(1);

    private const int ParallelRequests = 20;

    [SetUp]
    public void CreateStore() => _fixture = new TokenStoreFixture();

    [TearDown]
    public void DisposeStore() => _fixture.Dispose();

    [Test]
    public async Task GetCurrent_ReturnsSameTokens_WhenMoreThanFiveMinutesAreLeft()
    {
        // Arrange
        var session = _fixture.Session("A", TimeSpan.FromMinutes(5) + _moment);

        // Act
        var result = await _fixture.GetCurrent(session);

        // Assert
        result.Value.ShouldBe(session.Tokens);
        _fixture.Renewals.ShouldBe(0);
    }

    [Test]
    public async Task GetCurrent_Renews_WhenFiveMinutesAreLeft()
    {
        // Arrange
        var renewed = _fixture.Tokens("B", _fresh);
        _fixture.Renews("A", renewed);

        // Act
        var result = await _fixture.GetCurrent(_fixture.Session("A", TimeSpan.FromMinutes(5)));

        // Assert
        result.Value.ShouldBe(renewed);
    }

    [Test]
    public async Task GetCurrent_PassesSubject_WhenItRenews()
    {
        // Arrange
        var session = _fixture.Session("A", _expiring);
        _fixture.Renews("A", _fixture.Tokens("B", _fresh));

        // Act
        await _fixture.GetCurrent(session);

        // Assert
        await _fixture.Provider.Received(1).Renew(session.Tokens, session.Subject);
    }

    [Test]
    public async Task GetCurrent_RenewsOnce_WhenRequestsAreParallel()
    {
        // Arrange
        var session = _fixture.Session("A", _expiring);
        var renewed = _fixture.Tokens("B", _fresh);
        var renewal = _fixture.HoldsRenewal("A");
        var requests = await StartTogether(session);

        // Act
        renewal.SetResult(renewed);
        var results = await Task.WhenAll(requests);

        // Assert
        results.ShouldAllBe(result => renewed.Equals(result.Value));
        _fixture.Renewals.ShouldBe(1);
    }

    [Test]
    public async Task GetCurrent_FollowsChain_WhenRequestIsLate()
    {
        // Arrange
        var oldSession = _fixture.Session("A", _expiring);
        await RenewTwice(oldSession);

        // Act
        var result = await _fixture.GetCurrent(oldSession);

        // Assert
        result.Value.ShouldBeOfType<SessionTokens>().RefreshToken.ShouldBe("refresh-C");
        _fixture.Renewals.ShouldBe(2);
    }

    // A provider whose access tokens live five minutes or less must not cause an endless loop of renewals.
    [Test]
    public async Task GetCurrent_WaitsForOneRenewal_WhenNewTokensLiveFiveMinutes()
    {
        // Arrange
        var session = _fixture.Session("A", _expiring);
        var renewed = _fixture.Tokens("B", TimeSpan.FromMinutes(5));
        var renewal = _fixture.HoldsRenewal("A");
        var requests = await StartTogether(session);

        // Act
        renewal.SetResult(renewed);
        var results = await Task.WhenAll(requests);

        // Assert
        results.ShouldAllBe(result => renewed.Equals(result.Value));
        _fixture.Renewals.ShouldBe(1);
    }

    [Test]
    public async Task GetCurrent_ReturnsUnavailable_WhenRenewedTokensAreAlreadyExpired()
    {
        // Arrange
        _fixture.Renews("A", _fixture.Tokens("B", TimeSpan.Zero));

        // Act
        var result = await _fixture.GetCurrent(_fixture.Session("A", _expiring));

        // Assert
        result.Value.ShouldBeOfType<ProviderUnavailableError>();
        _fixture.Renewals.ShouldBe(1);
    }

    [Test]
    public async Task GetCurrent_CompletesForOthers_WhenOneCallerIsCancelled()
    {
        // Arrange
        var session = _fixture.Session("A", _expiring);
        var renewed = _fixture.Tokens("B", _fresh);
        var renewal = _fixture.HoldsRenewal("A");
        using var leaves = new CancellationTokenSource();
        var cancelled = _fixture.Store.GetCurrent(session, leaves.Token);
        var other = _fixture.GetCurrent(session);

        // Act
        await leaves.CancelAsync();
        renewal.SetResult(renewed);
        var result = await other;

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(cancelled);
        result.Value.ShouldBe(renewed);
        _fixture.Renewals.ShouldBe(1);
    }

    [TestCaseSource(nameof(Errors))]
    public async Task GetCurrent_ReturnsOldTokens_WhenRenewalFailsBeforeExpiry(RenewalFailure failure)
    {
        // Arrange
        var session = _fixture.Session("A", _moment);
        _fixture.Renews("A", failure.Result);

        // Act
        var result = await _fixture.GetCurrent(session);

        // Assert
        result.Value.ShouldBe(session.Tokens);
    }

    [TestCaseSource(nameof(Errors))]
    public async Task GetCurrent_ReturnsError_WhenRenewalFailsAfterExpiry(RenewalFailure failure)
    {
        // Arrange
        _fixture.Renews("A", failure.Result);

        // Act
        var result = await _fixture.GetCurrent(_fixture.Session("A", TimeSpan.Zero));

        // Assert
        result.Value.ShouldBe(failure.Result.Value);
    }

    [TestCase(14.9, 1)]
    [TestCase(15, 2)]
    public async Task GetCurrent_AsksProviderAgain_WhenRefusalIsFifteenMinutesOld(double minutes, int renewals)
    {
        // Arrange
        var session = _fixture.Session("A", TimeSpan.Zero);
        _fixture.Renews("A", new SessionRefusedError());
        await _fixture.GetCurrent(session);
        _fixture.Clock.Advance(TimeSpan.FromMinutes(minutes));

        // Act
        await _fixture.GetCurrent(session);

        // Assert
        _fixture.Renewals.ShouldBe(renewals);
    }

    [TestCase(9, 1)]
    [TestCase(10, 2)]
    public async Task GetCurrent_AsksProviderAgain_WhenItWasUnavailableTenSecondsAgo(int seconds, int renewals)
    {
        // Arrange
        var session = _fixture.Session("A", TimeSpan.Zero);
        _fixture.Renews("A", new ProviderUnavailableError());
        await _fixture.GetCurrent(session);
        _fixture.Clock.Advance(TimeSpan.FromSeconds(seconds));

        // Act
        await _fixture.GetCurrent(session);

        // Assert
        _fixture.Renewals.ShouldBe(renewals);
    }

    // The retention starts when the provider answers, not when the renewal starts.
    [Test]
    public async Task GetCurrent_RemembersFailure_WhenProviderAnsweredLate()
    {
        // Arrange
        var session = _fixture.Session("A", TimeSpan.Zero);
        var renewal = _fixture.HoldsRenewal("A");
        var first = _fixture.GetCurrent(session);
        _fixture.Clock.Advance(TimeSpan.FromSeconds(10));
        renewal.SetResult(new ProviderUnavailableError());
        await first;
        _fixture.Clock.Advance(TimeSpan.FromSeconds(9));

        // Act
        await _fixture.GetCurrent(session);

        // Assert
        _fixture.Renewals.ShouldBe(1);
    }

    [Test]
    public async Task GetCurrent_ForgetsRenewal_WhenNewAccessTokenExpires()
    {
        // Arrange
        var session = _fixture.Session("A", _expiring);
        _fixture.Renews("A", _fixture.Tokens("B", _fresh));
        await _fixture.GetCurrent(session);
        _fixture.Clock.Advance(_fresh);

        // Act
        await _fixture.GetCurrent(session);

        // Assert
        await _fixture
            .Provider.Received(2)
            .Renew(Arg.Is<SessionTokens>(tokens => tokens.RefreshToken == "refresh-A"), Arg.Any<string>());
    }

    [Test]
    public async Task GetCurrent_RenewsAgain_WhenRenewalThrew()
    {
        // Arrange
        var session = _fixture.Session("A", _expiring);
        var renewed = _fixture.Tokens("B", _fresh);
        var broken = _fixture.HoldsRenewal("A");
        broken.SetException(new InvalidOperationException("broken"));
        await Should.ThrowAsync<InvalidOperationException>(_fixture.GetCurrent(session));
        _fixture.Renews("A", renewed);

        // Act
        var result = await _fixture.GetCurrent(session);

        // Assert
        result.Value.ShouldBe(renewed);
    }

    // Every waiting request may be gone by then, so the store itself reports it.
    [Test]
    public async Task GetCurrent_LogsOnlyExceptionType_WhenRenewalThrew()
    {
        // Arrange
        _fixture.HoldsRenewal("A").SetException(new InvalidOperationException("private-text"));

        // Act and Assert
        await Should.ThrowAsync<InvalidOperationException>(_fixture.GetCurrent(_fixture.Session("A", _expiring)));

        // Assert
        var record = _fixture.Logs.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Error);
        record.Message.ShouldContain(nameof(InvalidOperationException));
        $"{record.Message} {record.Exception}".ShouldNotContain("private-text");
    }

    [Test]
    public async Task GetCurrent_KeepsSessionsApart_WhenTwoSessionsRenew()
    {
        // Arrange
        var firstTokens = _fixture.Tokens("A2", _fresh);
        var secondTokens = _fixture.Tokens("B2", _fresh);
        var firstRenewal = _fixture.HoldsRenewal("A");
        var secondRenewal = _fixture.HoldsRenewal("B");
        var first = _fixture.GetCurrent(_fixture.Session("A", _expiring));
        var second = _fixture.GetCurrent(_fixture.Session("B", _expiring, "session-2"));

        // Act
        secondRenewal.SetResult(secondTokens);
        firstRenewal.SetResult(firstTokens);
        var results = await Task.WhenAll(first, second);

        // Assert
        results.Select(result => result.Value).ShouldBe([firstTokens, secondTokens]);
    }

    private static IEnumerable<RenewalFailure> Errors() =>
        [new(new SessionRefusedError()), new(new ProviderUnavailableError())];

    // Every request has a thread of its own, and the barrier lets all of them into the store at the same moment.
    private async Task<Task<CurrentTokensResult>[]> StartTogether(PanelSession session)
    {
        using var start = new Barrier(ParallelRequests);
        List<Task<Task<CurrentTokensResult>>> threads = [];
        for (var i = 0; i < ParallelRequests; i++)
            threads.Add(StartOnThread(session, start));

        return await Task.WhenAll(threads);
    }

    private Task<Task<CurrentTokensResult>> StartOnThread(PanelSession session, Barrier start) =>
        Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait();
                return _fixture.GetCurrent(session);
            },
            TaskCreationOptions.LongRunning
        );

    // A renewed to B, then B to C.
    private async Task RenewTwice(PanelSession session)
    {
        _fixture.Renews("A", _fixture.Tokens("B", _fresh));
        await _fixture.GetCurrent(session);
        _fixture.Clock.Advance(TimeSpan.FromMinutes(11));
        _fixture.Renews("B", _fixture.Tokens("C", _fresh));
        await _fixture.GetCurrent(session);
    }

    // Public because NUnit passes it to public test methods.
    public sealed class RenewalFailure
    {
        internal RenewalFailure(RenewalResult result)
        {
            Result = result;
        }

        internal RenewalResult Result { get; }

        public override string ToString() => Result.Value!.GetType().Name;
    }
}
