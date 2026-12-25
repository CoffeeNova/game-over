namespace GameOver.Windows.Application.Sessions;

// A reused session number with another user is another sign-in.
internal sealed record SignIn(int SessionId, string UserSid);
