using System.Diagnostics;
using System.Security.Principal;
using GameOver.Windows.Application.Sessions;
using GameOver.Windows.Infrastructure.Sessions;

namespace GameOver.Windows.IntegrationTests.Sessions;

// Without LocalSystem there is no session token, so these tests cover the account name path.
public class WindowsSessionsTests
{
    [Test]
    public void Read_ReturnsSessionZeroWithoutUser_WhenCalled()
    {
        // Act
        var readings = Read();

        // Assert
        var services = readings.Single(reading => reading.SessionId == 0);
        services.UserSid.ShouldBeNull();
        services.LockState.ShouldBe(SessionLockState.Unknown);
    }

    [Test]
    public void Read_ReturnsCurrentUserSid_WhenTestRunsInUserSession()
    {
        // Arrange
        using var process = Process.GetCurrentProcess();
        Assume.That(process.SessionId, Is.Not.Zero);
        using var identity = WindowsIdentity.GetCurrent();

        // Act
        var readings = Read();

        // Assert
        var own = readings.Single(reading => reading.SessionId == process.SessionId);
        own.UserSid.ShouldBe(identity.User!.Value);
    }

    [Test]
    public void Read_MarksAtMostOneSessionActive_WhenCalled()
    {
        // Act
        var readings = Read();

        // Assert
        readings.Count(reading => reading.IsActiveConsole).ShouldBeLessThanOrEqualTo(1);
    }

    private static IReadOnlyList<SessionReading> Read() =>
        new WindowsSessions().Read().Value.ShouldBeOfType<SessionReadings>().Sessions;
}
