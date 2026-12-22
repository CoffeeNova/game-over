using System.Diagnostics;

namespace GameOver.Windows.Application.Sessions;

internal sealed class SessionReader : ISessionReader
{
    private readonly IWindowsSessions _sessions;

    public SessionReader(IWindowsSessions sessions)
    {
        _sessions = sessions;
    }

    public ReadSessionsResult Read() =>
        _sessions.ReadSessionIds() switch
        {
            SessionIds ids => ReadEach(ids.Values),
            SessionsUnavailableError error => error,
            null => throw new UnreachableException(),
        };

    private SessionReadings ReadEach(IReadOnlyList<int> sessionIds)
    {
        var console = _sessions.ReadActiveConsoleId();
        List<SessionReading> readings = [];
        List<UnreadSession> unread = [];
        foreach (var sessionId in sessionIds)
        {
            var isConsole = sessionId == console;
            Action add = _sessions.ReadUser(sessionId) switch
            {
                SignedInUser user => () => readings.Add(SignedIn(sessionId, user.Sid, isConsole)),
                NoUser => () => readings.Add(SignedOut(sessionId, isConsole)),
                SessionGone => () => { },
                UserUnreadableError error => () => unread.Add(Unread(sessionId, isConsole, error.Win32Error)),
                null => throw new UnreachableException(),
            };
            add();
        }

        return new SessionReadings(readings, unread);
    }

    private SessionReading SignedIn(int sessionId, string sid, bool isActiveConsole) =>
        new(sessionId, sid, isActiveConsole, _sessions.ReadLockState(sessionId));

    private static SessionReading SignedOut(int sessionId, bool isActiveConsole) =>
        new(sessionId, null, isActiveConsole, SessionLockState.Unknown);

    private UnreadSession Unread(int sessionId, bool isActiveConsole, int error) =>
        new(sessionId, isActiveConsole, _sessions.ReadLockState(sessionId), error);
}
