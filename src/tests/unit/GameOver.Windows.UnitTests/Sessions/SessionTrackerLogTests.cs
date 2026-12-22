using GameOver.Windows.Application.Sessions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using static GameOver.Windows.UnitTests.Sessions.TestSessions;

namespace GameOver.Windows.UnitTests.Sessions;

public class SessionTrackerLogTests
{
    private FakeWindowsSessions _windows = null!;
    private FakeLogger<SessionTracker> _logger = null!;
    private SessionTracker _tracker = null!;

    [SetUp]
    public void SetUp()
    {
        _windows = new FakeWindowsSessions();
        _logger = new FakeLogger<SessionTracker>();
        _tracker = new SessionTracker(_windows, _logger);
    }

    [Test]
    public void Refresh_LogsNothing_WhenStateIsEqual()
    {
        // Arrange
        Read(ChildA());
        _logger.Collector.Clear();

        // Act
        Read(ChildA());

        // Assert
        Records.ShouldBeEmpty();
    }

    [Test]
    public void Refresh_LogsChange_WhenSessionStartsLocksAndEnds()
    {
        // Act
        Read(ChildA());
        Read(ChildA(lockState: SessionLockState.Locked));
        Read();

        // Assert
        Records.Count.ShouldBe(3);
        Records.ShouldAllBe(record => record.Level == LogLevel.Information);
        Records.ShouldAllBe(record => record.GetStructuredStateValue("SessionId") == "1");
    }

    [Test]
    public void Refresh_LogsEndAndStart_WhenSessionIdGetsAnotherUser()
    {
        // Arrange
        Read(ChildA());
        _logger.Collector.Clear();

        // Act
        Read(new SessionReading(1, SidB, IsActiveConsole: true, SessionLockState.Unlocked));

        // Assert
        Records.Count.ShouldBe(2);
        Records[0].Message.ShouldContain("ended");
        Records[1].Message.ShouldContain("started");
        Records.ShouldAllBe(record => record.GetStructuredStateValue("SessionId") == "1");
    }

    [Test]
    public void Refresh_WarnsOnce_WhenReadKeepsFailing()
    {
        // Arrange
        _windows.Fail(5);

        // Act
        _tracker.Refresh();
        _tracker.Refresh();
        _tracker.Refresh();
        Read();
        _windows.Fail(5);
        _tracker.Refresh();

        // Assert
        Records.Select(record => record.Level).ShouldBe([LogLevel.Warning, LogLevel.Information, LogLevel.Warning]);
        Records[0].GetStructuredStateValue("Win32Error").ShouldBe("5");
    }

    [Test]
    public void Refresh_WarnsOnce_WhenConsoleLockStateStaysUnknown()
    {
        // Act
        Read(ChildA(lockState: SessionLockState.Unknown));
        Read(ChildA(lockState: SessionLockState.Unknown));
        Read(ChildA());
        Read(ChildA(lockState: SessionLockState.Unknown));

        // Assert
        Warnings.Count.ShouldBe(2);
    }

    [Test]
    public void Refresh_WarnsAgain_WhenUnknownSessionReturnsToConsole()
    {
        // Act
        Read(ChildA(lockState: SessionLockState.Unknown));
        Read(ChildA(console: false, lockState: SessionLockState.Unknown));
        Read(ChildA(lockState: SessionLockState.Unknown));

        // Assert
        Warnings.Count.ShouldBe(2);
    }

    [Test]
    public void Refresh_WarnsAgain_WhenUnknownSessionIdGetsAnotherUser()
    {
        // Act
        Read(ChildA(lockState: SessionLockState.Unknown));
        Read(new SessionReading(1, SidB, IsActiveConsole: true, SessionLockState.Unknown));

        // Assert
        Warnings.Count.ShouldBe(2);
    }

    [Test]
    public void Refresh_DoesNotWarn_WhenOtherSessionLockStateIsUnknown()
    {
        // Act
        Read(ChildA(), ChildB(lockState: SessionLockState.Unknown));

        // Assert
        Warnings.ShouldBeEmpty();
    }

    [Test]
    public void Refresh_LogsNoSid_WhenSessionsChange()
    {
        // Act
        Read(ChildA(lockState: SessionLockState.Unknown), ChildB());
        Read(ChildB(console: true));
        Read();

        // Assert
        Records.ShouldNotBeEmpty();
        Records.SelectMany(Texts).ShouldNotContain(text => text.Contains("S-1-", StringComparison.Ordinal));
    }

    private IReadOnlyList<FakeLogRecord> Records => _logger.Collector.GetSnapshot();

    private IReadOnlyList<FakeLogRecord> Warnings => [.. Records.Where(record => record.Level == LogLevel.Warning)];

    private static IEnumerable<string> Texts(FakeLogRecord record) =>
        [record.Message, .. record.StructuredState?.Select(value => value.Value ?? string.Empty) ?? []];

    private void Read(params SessionReading[] sessions)
    {
        _windows.Set(sessions);
        _tracker.Refresh();
    }
}
