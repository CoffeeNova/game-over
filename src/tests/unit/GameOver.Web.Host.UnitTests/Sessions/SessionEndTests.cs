using GameOver.Web.Host.Provider;
using GameOver.Web.Host.Sessions;

namespace GameOver.Web.Host.UnitTests.Sessions;

public sealed class SessionEndTests
{
    private TokenStoreFixture _fixture;

    private static readonly TimeSpan _fresh = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan _expiring = TimeSpan.FromMinutes(4);

    [SetUp]
    public void CreateStore() => _fixture = new TokenStoreFixture();

    [TearDown]
    public void DisposeStore() => _fixture.Dispose();

    [TestCase(14)]
    [TestCase(4)]
    public async Task GetCurrent_ReturnsRefused_WhenSessionIsEnded(int minutesLeft)
    {
        // Arrange
        var session = _fixture.Session("A", TimeSpan.FromMinutes(minutesLeft));
        await _fixture.Store.End(session);

        // Act
        var result = await _fixture.GetCurrent(session);

        // Assert
        result.Value.ShouldBeOfType<SessionRefusedError>();
        _fixture.Renewals.ShouldBe(0);
    }

    [Test]
    public async Task GetCurrent_ReturnsRefused_WhenSessionEndsDuringSuccessfulRenewal()
    {
        // Act
        var result = await EndDuringRenewal(_fixture.Tokens("B", _fresh));

        // Assert
        result.Value.ShouldBeOfType<SessionRefusedError>();
    }

    [Test]
    public async Task GetCurrent_ReturnsRefused_WhenSessionEndsDuringFailedRenewal()
    {
        // Act
        var result = await EndDuringRenewal(new ProviderUnavailableError());

        // Assert
        result.Value.ShouldBeOfType<SessionRefusedError>();
    }

    [Test]
    public async Task End_ReturnsNewestTokens_WhenRenewalIsRunning()
    {
        // Arrange
        var session = _fixture.Session("A", _expiring);
        var renewed = _fixture.Tokens("B", _fresh);
        var renewal = _fixture.HoldsRenewal("A");
        var request = _fixture.GetCurrent(session);
        var end = _fixture.Store.End(session);

        // Act
        renewal.SetResult(renewed);
        var newest = await end;

        // Assert
        newest.ShouldBe(renewed);
        await request;
    }

    [Test]
    public async Task End_ReturnsNewestTokens_WhenSessionIsOld()
    {
        // Arrange
        var oldSession = _fixture.Session("A", _expiring);
        _fixture.Renews("A", _fixture.Tokens("B", _fresh));
        await _fixture.GetCurrent(oldSession);
        _fixture.Clock.Advance(TimeSpan.FromMinutes(11));
        var newestTokens = _fixture.Tokens("C", _fresh);
        _fixture.Renews("B", newestTokens);
        await _fixture.GetCurrent(oldSession);

        // Act
        var newest = await _fixture.Store.End(oldSession);

        // Assert
        newest.ShouldBe(newestTokens);
        _fixture.Renewals.ShouldBe(2);
    }

    [Test]
    public async Task End_ReturnsSessionTokens_WhenNothingWasRenewed()
    {
        // Arrange
        var session = _fixture.Session("A", _expiring);

        // Act
        var newest = await _fixture.Store.End(session);

        // Assert
        newest.ShouldBe(session.Tokens);
        _fixture.Renewals.ShouldBe(0);
    }

    [Test]
    public async Task End_ReturnsSessionTokens_WhenRenewalFailed()
    {
        // Arrange
        var session = _fixture.Session("A", _expiring);
        _fixture.Renews("A", new ProviderUnavailableError());
        await _fixture.GetCurrent(session);

        // Act
        var newest = await _fixture.Store.End(session);

        // Assert
        newest.ShouldBe(session.Tokens);
    }

    // An unexpected exception in a renewal must not stop the parent from signing out.
    [Test]
    public async Task End_ReturnsSessionTokens_WhenRunningRenewalThrows()
    {
        // Arrange
        var session = _fixture.Session("A", _expiring);
        var renewal = _fixture.HoldsRenewal("A");
        var request = _fixture.GetCurrent(session);
        var end = _fixture.Store.End(session);

        // Act
        renewal.SetException(new InvalidOperationException("broken"));
        var newest = await end;

        // Assert
        newest.ShouldBe(session.Tokens);
        await Should.ThrowAsync<InvalidOperationException>(request);
    }

    [Test]
    public async Task IsEnded_ReturnsTrue_WhenThatSessionWasEnded()
    {
        // Act
        await _fixture.Store.End(_fixture.Session("A", _fresh));

        // Assert
        _fixture.Store.IsEnded("session-1").ShouldBeTrue();
        _fixture.Store.IsEnded("session-2").ShouldBeFalse();
    }

    [Test]
    public async Task GetCurrent_ReturnsTokens_WhenAnotherSessionIsEnded()
    {
        // Arrange
        var session = _fixture.Session("A", _fresh);
        await _fixture.Store.End(_fixture.Session("B", _fresh, "session-2"));

        // Act
        var result = await _fixture.GetCurrent(session);

        // Assert
        result.Value.ShouldBe(session.Tokens);
    }

    [TestCase(14.9, typeof(SessionRefusedError))]
    [TestCase(15, typeof(SessionTokens))]
    public async Task GetCurrent_ForgetsMark_WhenFifteenMinutesHavePassed(double minutes, Type expected)
    {
        // Arrange
        var session = _fixture.Session("A", TimeSpan.FromHours(1));
        await _fixture.Store.End(session);
        _fixture.Clock.Advance(TimeSpan.FromMinutes(minutes));

        // Act
        var result = await _fixture.GetCurrent(session);

        // Assert
        result.Value.ShouldNotBeNull().GetType().ShouldBe(expected);
    }

    private async Task<CurrentTokensResult> EndDuringRenewal(RenewalResult renewalResult)
    {
        var session = _fixture.Session("A", _expiring);
        var renewal = _fixture.HoldsRenewal("A");
        var request = _fixture.GetCurrent(session);
        var end = _fixture.Store.End(session);
        renewal.SetResult(renewalResult);
        await end;
        return await request;
    }
}
