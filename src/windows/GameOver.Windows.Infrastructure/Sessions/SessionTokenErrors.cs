namespace GameOver.Windows.Infrastructure.Sessions;

// Errors of WTSQueryUserToken that mean there is no user to act for.
internal static class SessionTokenErrors
{
    public const int FileNotFound = 2;
    public const int NoToken = 1008;
    public const int SessionNotFound = 7022;

    public static bool MeansNoUser(int error) => error is FileNotFound or NoToken or SessionNotFound;
}
