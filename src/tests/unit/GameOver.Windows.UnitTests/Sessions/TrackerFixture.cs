using GameOver.Windows.Application.Sessions;
using GameOver.Windows.UnitTests.Accounting;
using Microsoft.Extensions.Logging.Testing;
using NSubstitute.Extensions;

namespace GameOver.Windows.UnitTests.Sessions;

internal sealed class TrackerFixture
{
    private readonly IWindowsSessions _windows = Substitute.For<IWindowsSessions>();

    public TrackerFixture()
    {
        Set();
        Tracker = new SessionTracker(new SessionReader(_windows), Clock, Logger);
    }

    public FakeUnbiasedClock Clock { get; } = new();

    public FakeLogger<SessionTracker> Logger { get; } = new();

    public SessionTracker Tracker { get; }

    public void Set(params SessionReading[] sessions)
    {
        SetIds(sessions.Select(session => session.SessionId));
        SetConsole(sessions.FirstOrDefault(session => session.IsActiveConsole)?.SessionId);
        foreach (var session in sessions)
            SetSession(session.SessionId, UserOf(session), session.LockState);
    }

    public void SetWithUnread(UnreadSession unread, params SessionReading[] sessions)
    {
        Set(sessions);
        SetIds([unread.SessionId, .. sessions.Select(session => session.SessionId)]);
        if (unread.IsActiveConsole)
            SetConsole(unread.SessionId);

        SetSession(unread.SessionId, new UserUnreadableError(unread.Win32Error), unread.LockState);
    }

    public void Fail(int win32Error) => SetIds(new SessionsUnavailableError(win32Error));

    // The lock state is the last value read, so the rest of the session is already captured during the hold.
    public void SetHeld(Action hold, SessionReading session)
    {
        Set(session);
        _windows
            .Configure()
            .ReadLockState(session.SessionId)
            .Returns(_ =>
            {
                hold();
                return session.LockState;
            });
    }

    public IReadOnlyList<UserSession> Read(params SessionReading[] sessions)
    {
        Set(sessions);
        Tracker.Refresh();
        return Tracker.Current;
    }

    private static ReadUserResult UserOf(SessionReading session)
    {
        if (session.UserSid is null)
            return new NoUser();

        return new SignedInUser(session.UserSid);
    }

    private void SetIds(IEnumerable<int> sessionIds) => SetIds(new SessionIds([.. sessionIds]));

    private void SetIds(ReadSessionIdsResult result) => _windows.Configure().ReadSessionIds().Returns(result);

    private void SetConsole(int? sessionId) => _windows.Configure().ReadActiveConsoleId().Returns(sessionId);

    // Configure, because a plain call here would run the hold of SetHeld.
    private void SetSession(int sessionId, ReadUserResult user, SessionLockState lockState)
    {
        _windows.Configure().ReadUser(sessionId).Returns(user);
        _windows.Configure().ReadLockState(sessionId).Returns(lockState);
    }
}
