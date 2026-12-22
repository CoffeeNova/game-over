namespace GameOver.Windows.Application.Sessions;

public enum SessionLockState
{
    Unknown,
    Locked,
    Unlocked,
}

// UserSid is null when no user is signed in to the session.
public sealed record SessionReading(int SessionId, string? UserSid, bool IsActiveConsole, SessionLockState LockState);

public sealed record UnreadSession(int SessionId, bool IsActiveConsole, SessionLockState LockState, int Win32Error);

public sealed record SessionReadings(IReadOnlyList<SessionReading> Sessions, IReadOnlyList<UnreadSession> Unread);

public sealed record SessionsUnavailableError(int Win32Error);

public union ReadSessionsResult(SessionReadings, SessionsUnavailableError);

public interface IWindowsSessions
{
    ReadSessionsResult Read();
}
