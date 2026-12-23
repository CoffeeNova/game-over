using GameOver.Windows.Application.Sessions;
using static GameOver.Windows.UnitTests.Sessions.TestSessions;

namespace GameOver.Windows.UnitTests.Sessions;

public class SessionTrackerTests
{
    private TrackerFixture _fixture = null!;

    [SetUp]
    public void SetUp() => _fixture = new TrackerFixture();

    [Test]
    public void Current_IsEmpty_WhenNothingWasRead() => _fixture.Tracker.Current.ShouldBeEmpty();

    [Test]
    public void Refresh_ExposesSession_WhenUserIsSignedIn()
    {
        // Act
        _fixture.Read(ChildA());

        // Assert
        _fixture.Tracker.Current.ShouldBe([new UserSession(1, SidA, IsActiveConsole: true, IsLocked: false)]);
    }

    [Test]
    public void Refresh_SkipsSession_WhenNoUserIsSignedIn()
    {
        // Act
        _fixture.Read(new SessionReading(3, null, IsActiveConsole: true, SessionLockState.Unknown));

        // Assert
        _fixture.Tracker.Current.ShouldBeEmpty();
    }

    [Test]
    public void Refresh_SkipsSessionZero_WhenItIsReported()
    {
        // Act
        _fixture.Read(new SessionReading(0, SidA, IsActiveConsole: false, SessionLockState.Unlocked));

        // Assert
        _fixture.Tracker.Current.ShouldBeEmpty();
    }

    [Test]
    public void Refresh_MarksRemoteSessionInactive_WhenItIsNotTheConsole()
    {
        // Act
        _fixture.Read(ChildA(console: false));

        // Assert
        _fixture.Tracker.Current.ShouldHaveSingleItem().IsActiveConsole.ShouldBeFalse();
    }

    [Test]
    public void Refresh_FollowsActiveChild_WhenUsersSwitch()
    {
        // Act
        var first = _fixture.Read(ChildA());
        var switching = _fixture.Read(ChildA(console: false), ChildB());
        var second = _fixture.Read(ChildA(console: false), ChildB(console: true));
        var back = _fixture.Read(ChildA(), ChildB());

        // Assert
        Active(first).ShouldBe([SidA]);
        Active(switching).ShouldBeEmpty();
        Active(second).ShouldBe([SidB]);
        Active(back).ShouldBe([SidA]);
        new[] { switching, second, back }.ShouldAllBe(state => state.Count == 2);
    }

    [Test]
    public void Refresh_FollowsLock_WhenSessionIsLockedAndUnlocked()
    {
        // Arrange
        SessionLockState[] states =
        [
            SessionLockState.Unlocked,
            SessionLockState.Locked,
            SessionLockState.Locked,
            SessionLockState.Unlocked,
        ];

        // Act
        var locked = states.Select(state => _fixture.Read(ChildA(lockState: state)).Single().IsLocked).ToList();

        // Assert
        locked.ShouldBe([false, true, true, false]);
    }

    [Test]
    public void Refresh_ReportsLocked_WhenStateWasNeverKnown()
    {
        // Act
        _fixture.Read(ChildA(lockState: SessionLockState.Unknown));

        // Assert
        _fixture.Tracker.Current.ShouldHaveSingleItem().IsLocked.ShouldBeTrue();
    }

    [TestCase(SessionLockState.Locked, true)]
    [TestCase(SessionLockState.Unlocked, false)]
    public void Refresh_KeepsLastLockState_WhenStateBecomesUnknown(SessionLockState last, bool isLocked)
    {
        // Arrange
        _fixture.Read(ChildA(lockState: last));
        _fixture.Clock.Advance(TimeSpan.FromMinutes(1));
        _fixture.Read(ChildA(lockState: SessionLockState.Unknown));
        _fixture.Clock.Advance(TimeSpan.FromMinutes(1));

        // Act
        _fixture.Read(ChildA(lockState: SessionLockState.Unknown));

        // Assert
        _fixture.Tracker.Current.ShouldHaveSingleItem().IsLocked.ShouldBe(isLocked);
    }

    [Test]
    public void Refresh_ReportsLocked_WhenStateIsUnknownForOverTwoMinutes()
    {
        // Arrange
        _fixture.Read(ChildA());
        _fixture.Clock.Advance(TimeSpan.FromMinutes(1));
        _fixture.Read(ChildA(lockState: SessionLockState.Unknown));
        _fixture.Clock.Advance(TimeSpan.FromSeconds(61));

        // Act
        _fixture.Read(ChildA(lockState: SessionLockState.Unknown));

        // Assert
        _fixture.Tracker.Current.ShouldHaveSingleItem().IsLocked.ShouldBeTrue();
    }

    [Test]
    public void Refresh_ReportsLocked_WhenNewSignInHasUnknownState()
    {
        // Arrange
        _fixture.Read(ChildA());

        // Act
        _fixture.Read(new SessionReading(1, SidB, IsActiveConsole: true, SessionLockState.Unknown));

        // Assert
        _fixture.Tracker.Current.ShouldHaveSingleItem().IsLocked.ShouldBeTrue();
    }

    [Test]
    public void Refresh_ReportsLocked_WhenSameUserSignsInAgainWithUnknownState()
    {
        // Arrange
        _fixture.Read(ChildA());
        _fixture.Read();

        // Act
        _fixture.Read(ChildA(lockState: SessionLockState.Unknown));

        // Assert
        _fixture.Tracker.Current.ShouldHaveSingleItem().IsLocked.ShouldBeTrue();
    }

    [TestCase(SessionLockState.Locked, true)]
    [TestCase(SessionLockState.Unlocked, false)]
    public void Refresh_KeepsLastLockState_WhenUserIsUnreadableAndStateUnknown(SessionLockState last, bool isLocked)
    {
        // Arrange
        _fixture.Read(ChildA(lockState: last));
        _fixture.SetWithUnread(Unread(1, console: true, SessionLockState.Unknown));

        // Act
        _fixture.Tracker.Refresh();

        // Assert
        _fixture.Tracker.Current.ShouldHaveSingleItem().IsLocked.ShouldBe(isLocked);
    }

    [Test]
    public void Refresh_RemovesSession_WhenUserSignsOut()
    {
        // Arrange
        _fixture.Read(ChildA(), ChildB());

        // Act
        _fixture.Read(ChildB());

        // Assert
        _fixture.Tracker.Current.ShouldHaveSingleItem().UserSid.ShouldBe(SidB);
    }

    [Test]
    public void Refresh_OrdersSessionsById_WhenReadingIsUnordered()
    {
        // Act
        _fixture.Read(ChildB(), ChildA());

        // Assert
        _fixture.Tracker.Current.Select(session => session.SessionId).ShouldBe([1, 2]);
    }

    [Test]
    public void Refresh_KeepsLastState_WhenReadFails()
    {
        // Arrange
        _fixture.Read(ChildA());
        _fixture.Fail(5);

        // Act
        _fixture.Tracker.Refresh();

        // Assert
        _fixture.Tracker.Current.ShouldHaveSingleItem().UserSid.ShouldBe(SidA);
    }

    [Test]
    public void Refresh_PublishesNewState_WhenReadWorksAgain()
    {
        // Arrange
        _fixture.Read(ChildA());
        _fixture.Fail(5);
        _fixture.Tracker.Refresh();

        // Act
        _fixture.Read(ChildB());

        // Assert
        _fixture.Tracker.Current.ShouldHaveSingleItem().UserSid.ShouldBe(SidB);
    }

    [Test]
    public async Task Refresh_KeepsNewestState_WhenCallsOverlap()
    {
        // Arrange
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var first = StartHeldRefresh(entered, release);
        _fixture.Set(ChildB());

        // Act
        using var secondStarted = new ManualResetEventSlim();
        var second = StartRefresh(secondStarted);
        secondStarted.Wait(Timeout).ShouldBeTrue();
        await Task.WhenAny(second, Task.Delay(200, Token));
        release.Set();
        await Task.WhenAll(first, second).WaitAsync(Timeout, Token);

        // Assert
        _fixture.Tracker.Current.ShouldHaveSingleItem().UserSid.ShouldBe(SidB);
    }

    [Test]
    public async Task Current_ReturnsLastState_WhenReadDoesNotReturn()
    {
        // Arrange
        _fixture.Read(ChildA());
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var refresh = StartHeldRefresh(entered, release);

        // Act
        var current = Task.Run(() => _fixture.Tracker.Current, Token);
        var returnedDuringRead = await Task.WhenAny(current, Task.Delay(TimeSpan.FromSeconds(1), Token)) == current;
        release.Set();
        await refresh.WaitAsync(Timeout, Token);
        var state = await current;

        // Assert
        returnedDuringRead.ShouldBeTrue();
        state.ShouldHaveSingleItem().UserSid.ShouldBe(SidA);
    }

    [Test]
    public async Task Watch_YieldsStateAndEnds_WhenReadDoesNotReturn()
    {
        // Arrange
        _fixture.Read(ChildA());
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var refresh = StartHeldRefresh(entered, release);

        // Act
        var watch = Task.Run(WatchOnceAndCancel, Token);
        var endedDuringRead = await Task.WhenAny(watch, Task.Delay(TimeSpan.FromSeconds(1), Token)) == watch;
        release.Set();
        await Task.WhenAll(refresh, watch).WaitAsync(Timeout, Token);
        var state = await watch;

        // Assert
        endedDuringRead.ShouldBeTrue();
        state.ShouldHaveSingleItem().UserSid.ShouldBe(SidA);
    }

    [Test]
    public void Refresh_FollowsOtherSessions_WhenOneSessionCannotBeRead()
    {
        // Arrange
        _fixture.Read(ChildA(), ChildB());
        _fixture.SetWithUnread(Unread(1, console: false), ChildB(console: true));

        // Act
        _fixture.Tracker.Refresh();

        // Assert
        _fixture.Tracker.Current.ShouldBe([
            new UserSession(1, SidA, IsActiveConsole: false, IsLocked: false),
            new UserSession(2, SidB, IsActiveConsole: true, IsLocked: false),
        ]);
    }

    [Test]
    public void Refresh_FollowsLock_WhenUserOfSessionCannotBeRead()
    {
        // Arrange
        _fixture.Read(ChildA());
        _fixture.SetWithUnread(Unread(1, console: true, SessionLockState.Locked));

        // Act
        _fixture.Tracker.Refresh();

        // Assert
        _fixture.Tracker.Current.ShouldHaveSingleItem().IsLocked.ShouldBeTrue();
    }

    [Test]
    public void Refresh_SkipsSession_WhenItWasNeverRead()
    {
        // Arrange
        _fixture.SetWithUnread(Unread(1, console: true));

        // Act
        _fixture.Tracker.Refresh();

        // Assert
        _fixture.Tracker.Current.ShouldBeEmpty();
    }

    [Test]
    public void StateAge_IsNull_WhenNothingWasRead()
    {
        // Arrange
        _fixture.Fail(5);

        // Act
        _fixture.Tracker.Refresh();

        // Assert
        _fixture.Tracker.StateAge.ShouldBeNull();
    }

    [Test]
    public void StateAge_Grows_WhenReadsFail()
    {
        // Arrange
        _fixture.Read(ChildA());
        _fixture.Clock.Advance(TimeSpan.FromMinutes(3));
        _fixture.Fail(5);

        // Act
        _fixture.Tracker.Refresh();

        // Assert
        _fixture.Tracker.StateAge.ShouldBe(TimeSpan.FromMinutes(3));
    }

    [Test]
    public void StateAge_IsZero_WhenReadSucceedsAgain()
    {
        // Arrange
        _fixture.Read(ChildA());
        _fixture.Clock.Advance(TimeSpan.FromMinutes(3));
        _fixture.Fail(5);
        _fixture.Tracker.Refresh();

        // Act
        _fixture.Read(ChildA());

        // Assert
        _fixture.Tracker.StateAge.ShouldBe(TimeSpan.Zero);
    }

    private static TimeSpan Timeout => TimeSpan.FromSeconds(5);

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static IEnumerable<string> Active(IReadOnlyList<UserSession> state) =>
        state.Where(session => session.IsActiveConsole).Select(session => session.UserSid);

    private async Task<IReadOnlyList<UserSession>> WatchOnceAndCancel()
    {
        using var cancellation = new CancellationTokenSource();
        await using var states = _fixture.Tracker.Watch(cancellation.Token).GetAsyncEnumerator(Token);
        await states.MoveNextAsync();
        var first = states.Current;
        await cancellation.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => states.MoveNextAsync().AsTask());
        return first;
    }

    // A dedicated thread, so a busy thread pool cannot delay the call until after the release.
    private Task StartRefresh(ManualResetEventSlim started) =>
        Task.Factory.StartNew(
            () =>
            {
                started.Set();
                _fixture.Tracker.Refresh();
            },
            Token,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default
        );

    // A refresh that has read child A and is stopped before it can publish.
    private Task StartHeldRefresh(ManualResetEventSlim entered, ManualResetEventSlim release)
    {
        _fixture.SetHeld(
            () =>
            {
                entered.Set();
                release.Wait(Timeout);
            },
            ChildA()
        );
        var refresh = Task.Run(_fixture.Tracker.Refresh, Token);
        entered.Wait(Timeout).ShouldBeTrue();
        return refresh;
    }
}
