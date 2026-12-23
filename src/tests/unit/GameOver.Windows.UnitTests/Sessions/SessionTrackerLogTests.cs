using GameOver.Windows.Application.Sessions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using static GameOver.Windows.UnitTests.Sessions.TestSessions;

namespace GameOver.Windows.UnitTests.Sessions;

public class SessionTrackerLogTests
{
    private TrackerFixture _fixture = null!;

    [SetUp]
    public void SetUp() => _fixture = new TrackerFixture();

    [Test]
    public void Refresh_LogsNothing_WhenStateIsEqual()
    {
        // Arrange
        _fixture.Read(ChildA());
        _fixture.Logger.Collector.Clear();

        // Act
        _fixture.Read(ChildA());

        // Assert
        Records.ShouldBeEmpty();
    }

    [Test]
    public void Refresh_LogsChange_WhenSessionStartsLocksAndEnds()
    {
        // Act
        _fixture.Read(ChildA());
        _fixture.Read(ChildA(lockState: SessionLockState.Locked));
        _fixture.Read();

        // Assert
        Records.Count.ShouldBe(3);
        Records.ShouldAllBe(record => record.Level == LogLevel.Information);
        Records.ShouldAllBe(record => record.GetStructuredStateValue("SessionId") == "1");
    }

    [Test]
    public void Refresh_LogsEndAndStart_WhenSessionIdGetsAnotherUser()
    {
        // Arrange
        _fixture.Read(ChildA());
        _fixture.Logger.Collector.Clear();

        // Act
        _fixture.Read(new SessionReading(1, SidB, IsActiveConsole: true, SessionLockState.Unlocked));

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
        _fixture.Fail(5);

        // Act
        _fixture.Tracker.Refresh();
        _fixture.Tracker.Refresh();
        _fixture.Tracker.Refresh();
        _fixture.Read();
        _fixture.Fail(5);
        _fixture.Tracker.Refresh();

        // Assert
        Records.Select(record => record.Level).ShouldBe([LogLevel.Warning, LogLevel.Information, LogLevel.Warning]);
        Records[0].GetStructuredStateValue("Win32Error").ShouldBe("5");
    }

    [Test]
    public void Refresh_WarnsOnce_WhenSessionStaysUnreadable()
    {
        // Arrange
        _fixture.SetWithUnread(Unread(1, console: true));

        // Act
        _fixture.Tracker.Refresh();
        _fixture.Tracker.Refresh();

        // Assert
        var warning = Records.ShouldHaveSingleItem();
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.GetStructuredStateValue("Win32Error").ShouldBe("1332");
    }

    [Test]
    public void Refresh_WarnsOnce_WhenConsoleLockStateStaysUnknown()
    {
        // Act
        _fixture.Read(ChildA(lockState: SessionLockState.Unknown));
        _fixture.Read(ChildA(lockState: SessionLockState.Unknown));
        _fixture.Read(ChildA());
        _fixture.Read(ChildA(lockState: SessionLockState.Unknown));

        // Assert
        Warnings.Count.ShouldBe(2);
    }

    [Test]
    public void Refresh_WarnsAgain_WhenUnknownSessionReturnsToConsole()
    {
        // Act
        _fixture.Read(ChildA(lockState: SessionLockState.Unknown));
        _fixture.Read(ChildA(console: false, lockState: SessionLockState.Unknown));
        _fixture.Read(ChildA(lockState: SessionLockState.Unknown));

        // Assert
        Warnings.Count.ShouldBe(2);
    }

    [Test]
    public void Refresh_WarnsAgain_WhenUnknownSessionIdGetsAnotherUser()
    {
        // Act
        _fixture.Read(ChildA(lockState: SessionLockState.Unknown));
        _fixture.Read(new SessionReading(1, SidB, IsActiveConsole: true, SessionLockState.Unknown));

        // Assert
        Warnings.Count.ShouldBe(2);
    }

    [Test]
    public void Refresh_WarnsOfUnknownLockState_WhenConsoleUserCannotBeRead()
    {
        // Arrange
        _fixture.Read(ChildA());
        _fixture.Logger.Collector.Clear();
        _fixture.SetWithUnread(Unread(1, console: true, SessionLockState.Unknown));

        // Act
        _fixture.Tracker.Refresh();
        _fixture.Tracker.Refresh();

        // Assert
        Warnings.Count.ShouldBe(2);
        Warnings.ShouldContain(record => record.Message.Contains("Lock state", StringComparison.Ordinal));
        Warnings.ShouldNotContain(record => record.Message.Contains("counts as unlocked", StringComparison.Ordinal));
    }

    [Test]
    public void Refresh_DoesNotWarn_WhenOtherSessionLockStateIsUnknown()
    {
        // Act
        _fixture.Read(ChildA(), ChildB(lockState: SessionLockState.Unknown));

        // Assert
        Warnings.ShouldBeEmpty();
    }

    [Test]
    public void Refresh_LogsNoSid_WhenSessionsChange()
    {
        // Act
        _fixture.Read(ChildA(lockState: SessionLockState.Unknown), ChildB());
        _fixture.Read(ChildB(console: true));
        _fixture.Read();

        // Assert
        Records.ShouldNotBeEmpty();
        Records.SelectMany(Texts).ShouldNotContain(text => text.Contains("S-1-", StringComparison.Ordinal));
    }

    private IReadOnlyList<FakeLogRecord> Records => _fixture.Logger.Collector.GetSnapshot();

    private IReadOnlyList<FakeLogRecord> Warnings => [.. Records.Where(record => record.Level == LogLevel.Warning)];

    private static IEnumerable<string> Texts(FakeLogRecord record) =>
        [record.Message, .. record.StructuredState?.Select(value => value.Value ?? string.Empty) ?? []];
}
