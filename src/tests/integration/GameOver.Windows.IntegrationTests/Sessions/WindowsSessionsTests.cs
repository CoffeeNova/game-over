using System.Diagnostics;
using System.Security.Principal;
using GameOver.Windows.Application.Sessions;
using GameOver.Windows.Infrastructure.Sessions;

namespace GameOver.Windows.IntegrationTests.Sessions;

// Without LocalSystem there is no session token, so these tests cover the account name path.
public class WindowsSessionsTests
{
    private readonly WindowsSessions _sessions = new();

    private const int MissingSession = int.MaxValue;

    [Test]
    public void ReadSessionIds_ReturnsServicesAndOwnSession_WhenCalled()
    {
        // Arrange
        using var process = Process.GetCurrentProcess();

        // Act
        var ids = ReadIds();

        // Assert
        ids.ShouldContain(0);
        ids.ShouldContain(process.SessionId);
    }

    [Test]
    public void ReadActiveConsoleId_ReturnsListedSession_WhenConsoleIsAttached()
    {
        // Act
        var console = _sessions.ReadActiveConsoleId();

        // Assert
        Assume.That(console, Is.Not.Null);
        ReadIds().ShouldContain(console!.Value);
    }

    [Test]
    public void ReadUser_ReturnsNoUser_WhenSessionRunsServices()
    {
        // Act
        var user = _sessions.ReadUser(0);

        // Assert
        user.Value.ShouldBeOfType<NoUser>();
    }

    [Test]
    public void ReadUser_ReturnsCurrentUserSid_WhenTestRunsInUserSession()
    {
        // Arrange
        using var process = Process.GetCurrentProcess();
        Assume.That(process.SessionId, Is.Not.Zero);
        using var identity = WindowsIdentity.GetCurrent();

        // Act
        var user = _sessions.ReadUser(process.SessionId);

        // Assert
        user.Value.ShouldBe(new SignedInUser(identity.User!.Value));
    }

    [Test]
    public void ReadUser_ReturnsSessionGone_WhenSessionDoesNotExist()
    {
        // Act
        var user = _sessions.ReadUser(MissingSession);

        // Assert
        user.Value.ShouldBeOfType<SessionGone>();
    }

    [Test]
    public void ReadLockState_ReturnsUnknown_WhenSessionDoesNotExist()
    {
        // Act
        var lockState = _sessions.ReadLockState(MissingSession);

        // Assert
        lockState.ShouldBe(SessionLockState.Unknown);
    }

    private IReadOnlyList<int> ReadIds() => _sessions.ReadSessionIds().Value.ShouldBeOfType<SessionIds>().Values;
}
