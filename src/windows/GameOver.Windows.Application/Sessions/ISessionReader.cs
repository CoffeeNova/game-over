namespace GameOver.Windows.Application.Sessions;

// UserSid is null when no user is signed in to the session.
internal sealed record SessionReading(int SessionId, string? UserSid, bool IsActiveConsole, SessionLockState LockState);

internal sealed record UnreadSession(int SessionId, bool IsActiveConsole, SessionLockState LockState, int Win32Error);

internal sealed record SessionReadings(IReadOnlyList<SessionReading> Sessions, IReadOnlyList<UnreadSession> Unread);

internal union ReadSessionsResult(SessionReadings, SessionsUnavailableError);

internal interface ISessionReader
{
    ReadSessionsResult Read();
}
