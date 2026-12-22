using GameOver.Windows.Application.Sessions;
using static GameOver.Windows.UnitTests.Sessions.TestSessions;

namespace GameOver.Windows.UnitTests.Sessions;

public class SessionReaderTests
{
    private IWindowsSessions _windows = null!;
    private SessionReader _reader = null!;

    [SetUp]
    public void SetUp()
    {
        _windows = Substitute.For<IWindowsSessions>();
        _reader = new SessionReader(_windows);
    }

    [Test]
    public void Read_ReturnsError_WhenSessionsCannotBeListed()
    {
        // Arrange
        SetSessions(new SessionsUnavailableError(5));

        // Act
        var result = _reader.Read();

        // Assert
        result.Value.ShouldBe(new SessionsUnavailableError(5));
    }

    [Test]
    public void Read_ReturnsUserConsoleAndLockState_WhenUsersAreSignedIn()
    {
        // Arrange
        SetSessions(new SessionIds([1, 2]));
        _windows.ReadActiveConsoleId().Returns(2);
        SetUser(1, new SignedInUser(SidA), SessionLockState.Locked);
        SetUser(2, new SignedInUser(SidB), SessionLockState.Unlocked);

        // Act
        var readings = ReadSessions();

        // Assert
        readings.Unread.ShouldBeEmpty();
        readings.Sessions.ShouldBe([
            new SessionReading(1, SidA, IsActiveConsole: false, SessionLockState.Locked),
            new SessionReading(2, SidB, IsActiveConsole: true, SessionLockState.Unlocked),
        ]);
    }

    [Test]
    public void Read_MarksNoSessionActive_WhenNoConsoleIsAttached()
    {
        // Arrange
        SetSessions(new SessionIds([1]));
        _windows.ReadActiveConsoleId().Returns((int?)null);
        SetUser(1, new SignedInUser(SidA), SessionLockState.Unlocked);

        // Act
        var readings = ReadSessions();

        // Assert
        readings.Sessions.ShouldHaveSingleItem().IsActiveConsole.ShouldBeFalse();
    }

    [Test]
    public void Read_ReturnsUnknownLockState_WhenNoUserIsSignedIn()
    {
        // Arrange
        SetSessions(new SessionIds([1]));
        _windows.ReadActiveConsoleId().Returns(1);
        SetUser(1, new NoUser(), SessionLockState.Locked);

        // Act
        var readings = ReadSessions();

        // Assert
        readings.Sessions.ShouldBe([new SessionReading(1, null, IsActiveConsole: true, SessionLockState.Unknown)]);
    }

    [Test]
    public void Read_SkipsSession_WhenItEndsDuringRead()
    {
        // Arrange
        SetSessions(new SessionIds([1, 2]));
        SetUser(1, new SessionGone(), SessionLockState.Unknown);
        SetUser(2, new SignedInUser(SidB), SessionLockState.Unlocked);

        // Act
        var readings = ReadSessions();

        // Assert
        readings.Unread.ShouldBeEmpty();
        readings.Sessions.ShouldHaveSingleItem().SessionId.ShouldBe(2);
    }

    [Test]
    public void Read_ReportsSessionAsUnread_WhenItsUserCannotBeRead()
    {
        // Arrange
        SetSessions(new SessionIds([1, 2]));
        _windows.ReadActiveConsoleId().Returns(1);
        SetUser(1, new UserUnreadableError(1332), SessionLockState.Locked);
        SetUser(2, new SignedInUser(SidB), SessionLockState.Unlocked);

        // Act
        var readings = ReadSessions();

        // Assert
        readings.Unread.ShouldBe([Unread(1, console: true, SessionLockState.Locked)]);
        readings.Sessions.ShouldHaveSingleItem().SessionId.ShouldBe(2);
    }

    private void SetSessions(ReadSessionIdsResult result) => _windows.ReadSessionIds().Returns(result);

    private void SetUser(int sessionId, ReadUserResult user, SessionLockState lockState)
    {
        _windows.ReadUser(sessionId).Returns(user);
        _windows.ReadLockState(sessionId).Returns(lockState);
    }

    private SessionReadings ReadSessions() => _reader.Read().Value.ShouldBeOfType<SessionReadings>();
}
