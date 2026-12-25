namespace GameOver.Windows.Application.Sessions;

public sealed record UserSession(int SessionId, string UserSid, bool IsActiveConsole, bool IsLocked)
{
    internal SignIn SignIn => new(SessionId, UserSid);
}
