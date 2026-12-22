using GameOver.Windows.Application.Sessions;
using Microsoft.Extensions.Logging.Testing;
using static GameOver.Windows.UnitTests.Sessions.TestSessions;

namespace GameOver.Windows.UnitTests.Sessions;

public class SessionTrackerTests
{
    private FakeWindowsSessions _windows = null!;
    private SessionTracker _tracker = null!;

    [SetUp]
    public void SetUp()
    {
        _windows = new FakeWindowsSessions();
        _tracker = new SessionTracker(_windows, new FakeLogger<SessionTracker>());
    }

    [Test]
    public void Current_IsEmpty_WhenNothingWasRead() => _tracker.Current.ShouldBeEmpty();

    [Test]
    public void Refresh_ExposesSession_WhenUserIsSignedIn()
    {
        // Act
        Read(ChildA());

        // Assert
        _tracker.Current.ShouldBe([new UserSession(1, SidA, IsActiveConsole: true, IsLocked: false)]);
    }

    [Test]
    public void Refresh_SkipsSession_WhenNoUserIsSignedIn()
    {
        // Act
        Read(new SessionReading(3, null, IsActiveConsole: true, SessionLockState.Unknown));

        // Assert
        _tracker.Current.ShouldBeEmpty();
    }

    [Test]
    public void Refresh_SkipsSessionZero_WhenItIsReported()
    {
        // Act
        Read(new SessionReading(0, SidA, IsActiveConsole: false, SessionLockState.Unlocked));

        // Assert
        _tracker.Current.ShouldBeEmpty();
    }

    [Test]
    public void Refresh_MarksRemoteSessionInactive_WhenItIsNotTheConsole()
    {
        // Act
        Read(ChildA(console: false));

        // Assert
        _tracker.Current.ShouldHaveSingleItem().IsActiveConsole.ShouldBeFalse();
    }

    [Test]
    public void Refresh_FollowsActiveChild_WhenUsersSwitch()
    {
        // Act
        var first = Read(ChildA());
        var switching = Read(ChildA(console: false), ChildB());
        var second = Read(ChildA(console: false), ChildB(console: true));
        var back = Read(ChildA(), ChildB());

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
        var locked = states.Select(state => Read(ChildA(lockState: state)).Single().IsLocked).ToList();

        // Assert
        locked.ShouldBe([false, true, true, false]);
    }

    [Test]
    public void Refresh_TreatsSessionAsUnlocked_WhenLockStateIsUnknown()
    {
        // Act
        Read(ChildA(lockState: SessionLockState.Unknown));

        // Assert
        _tracker.Current.ShouldHaveSingleItem().IsLocked.ShouldBeFalse();
    }

    [Test]
    public void Refresh_RemovesSession_WhenUserSignsOut()
    {
        // Arrange
        Read(ChildA(), ChildB());

        // Act
        Read(ChildB());

        // Assert
        _tracker.Current.ShouldHaveSingleItem().UserSid.ShouldBe(SidB);
    }

    [Test]
    public void Refresh_OrdersSessionsById_WhenReadingIsUnordered()
    {
        // Act
        Read(ChildB(), ChildA());

        // Assert
        _tracker.Current.Select(session => session.SessionId).ShouldBe([1, 2]);
    }

    [Test]
    public void Refresh_KeepsLastState_WhenReadFails()
    {
        // Arrange
        Read(ChildA());
        _windows.Fail(5);

        // Act
        _tracker.Refresh();

        // Assert
        _tracker.Current.ShouldHaveSingleItem().UserSid.ShouldBe(SidA);
    }

    [Test]
    public void Refresh_PublishesNewState_WhenReadWorksAgain()
    {
        // Arrange
        Read(ChildA());
        _windows.Fail(5);
        _tracker.Refresh();

        // Act
        Read(ChildB());

        // Assert
        _tracker.Current.ShouldHaveSingleItem().UserSid.ShouldBe(SidB);
    }

    [Test]
    public async Task Refresh_KeepsNewestState_WhenCallsOverlap()
    {
        // Arrange
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var first = StartHeldRefresh(entered, release);
        _windows.Set(ChildB());

        // Act
        using var secondStarted = new ManualResetEventSlim();
        var second = StartRefresh(secondStarted);
        secondStarted.Wait(Timeout).ShouldBeTrue();
        await Task.WhenAny(second, Task.Delay(200, Token));
        release.Set();
        await Task.WhenAll(first, second).WaitAsync(Timeout, Token);

        // Assert
        _tracker.Current.ShouldHaveSingleItem().UserSid.ShouldBe(SidB);
    }

    [Test]
    public async Task Current_ReturnsLastState_WhenReadDoesNotReturn()
    {
        // Arrange
        Read(ChildA());
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var refresh = StartHeldRefresh(entered, release);

        // Act
        var current = Task.Run(() => _tracker.Current, Token);
        var returnedDuringRead = await Task.WhenAny(current, Task.Delay(TimeSpan.FromSeconds(1), Token)) == current;
        release.Set();
        await refresh.WaitAsync(Timeout, Token);

        // Assert
        returnedDuringRead.ShouldBeTrue();
        (await current).ShouldHaveSingleItem().UserSid.ShouldBe(SidA);
    }

    private static TimeSpan Timeout => TimeSpan.FromSeconds(5);

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static IEnumerable<string> Active(IReadOnlyList<UserSession> state) =>
        state.Where(session => session.IsActiveConsole).Select(session => session.UserSid);

    private IReadOnlyList<UserSession> Read(params SessionReading[] sessions)
    {
        _windows.Set(sessions);
        _tracker.Refresh();
        return _tracker.Current;
    }

    // A dedicated thread, so a busy thread pool cannot delay the call until after the release.
    private Task StartRefresh(ManualResetEventSlim started) =>
        Task.Factory.StartNew(
            () =>
            {
                started.Set();
                _tracker.Refresh();
            },
            Token,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default
        );

    // A refresh that has read child A and is stopped before it can publish.
    private Task StartHeldRefresh(ManualResetEventSlim entered, ManualResetEventSlim release)
    {
        _windows.Set(ChildA());
        _windows.DuringRead = () =>
        {
            _windows.DuringRead = null;
            entered.Set();
            release.Wait(Timeout);
        };
        var refresh = Task.Run(_tracker.Refresh, Token);
        entered.Wait(Timeout).ShouldBeTrue();
        return refresh;
    }
}
