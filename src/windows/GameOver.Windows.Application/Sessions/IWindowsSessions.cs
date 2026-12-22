namespace GameOver.Windows.Application.Sessions;

public enum SessionLockState
{
    Unknown,
    Locked,
    Unlocked,
}

public sealed record SessionIds(IReadOnlyList<int> Values);

public sealed record SessionsUnavailableError(int Win32Error);

public union ReadSessionIdsResult(SessionIds, SessionsUnavailableError);

public sealed record SignedInUser(string Sid);

public sealed record NoUser;

public sealed record SessionGone;

public sealed record UserUnreadableError(int Win32Error);

public union ReadUserResult(SignedInUser, NoUser, SessionGone, UserUnreadableError);

public interface IWindowsSessions
{
    ReadSessionIdsResult ReadSessionIds();

    // Null when no session is attached to the console.
    int? ReadActiveConsoleId();

    ReadUserResult ReadUser(int sessionId);

    SessionLockState ReadLockState(int sessionId);
}
