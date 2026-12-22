using GameOver.Windows.Application.Sessions;

namespace GameOver.Windows.UnitTests.Sessions;

// Child A signs in as session 1, child B as session 2.
internal static class TestSessions
{
    public const string SidA = "S-1-5-21-1-1-1-1001";
    public const string SidB = "S-1-5-21-1-1-1-1002";

    public static SessionReading ChildA(bool console = true, SessionLockState lockState = SessionLockState.Unlocked) =>
        new(1, SidA, console, lockState);

    public static SessionReading ChildB(bool console = false, SessionLockState lockState = SessionLockState.Unlocked) =>
        new(2, SidB, console, lockState);
}
