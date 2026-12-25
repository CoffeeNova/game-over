using GameOver.Windows.Domain.Accounting;
using GameOver.Windows.IntegrationTests.Support;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Windows.IntegrationTests.Hosting;

[NonParallelizable]
public class UsageMonitorTests
{
    private static readonly TimeSpan _step = TimeSpan.FromSeconds(5);

    // Ahead of the fake device clock, which starts in 2000.
    private static readonly DateTimeOffset _serverTime = new(2027, 1, 3, 10, 0, 0, TimeSpan.Zero);

    private const string Zone = "Europe/Berlin";

    private UsageTestHost _host = null!;

    [SetUp]
    public async Task SetUp() => _host = await UsageTestHost.Create(Token);

    [TearDown]
    public async Task TearDown() => await _host.DisposeAsync();

    [Test]
    public async Task StartAsync_ClosesLeftoverIntervals_WhenServiceCrashed()
    {
        // Arrange
        await _host.Store(Leftover(), Token);

        // Act
        await _host.Start(Token);

        // Assert
        await AssertIntervals((_step, true));
    }

    [Test]
    public async Task ExecuteAsync_SavesInterval_WhenTimerFiresForControlledAccount()
    {
        // Arrange
        await _host.Start(Token);

        // Act
        await _host.Step(Token);
        await _host.Step(Token);

        // Assert
        await AssertIntervals((_step * 2, false));
    }

    [Test]
    public async Task ExecuteAsync_ClosesInterval_WhenSessionLocks()
    {
        // Arrange
        await _host.Start(Token);
        await _host.Step(Token);

        // Act
        await _host.Lock(Token);

        // Assert
        await AssertIntervals((_step, true));
    }

    [Test]
    public async Task StopAsync_ClosesOpenInterval_WhenServiceStops()
    {
        // Arrange
        await _host.Start(Token);
        await _host.Step(Token);

        // Act
        await _host.Stop(Token);

        // Assert
        await AssertIntervals((_step, true));
    }

    [Test]
    public async Task ExecuteAsync_UsesNewScope_WhenNextStepRuns()
    {
        // Arrange
        await _host.Start(Token);
        var before = _host.UnitsOfWork;

        // Act
        await _host.Step(Token);
        await _host.Step(Token);

        // Assert
        _host.UnitsOfWork.ShouldBe(before + 2);
    }

    [Test]
    public async Task ExecuteAsync_KeepsRunning_WhenSaveFails()
    {
        // Arrange
        await _host.Start(Token);
        await _host.RefuseWrites(Token);
        await _host.Step(Token);
        await _host.AllowWrites(Token);

        // Act
        await _host.Step(Token, saves: 2);
        await _host.Step(Token);

        // Assert
        _host.IsStopping.ShouldBeFalse();
        await AssertIntervals((_step, false));
    }

    [Test]
    public async Task ExecuteAsync_ClosesOpenIntervals_WhenSavingWorksAgain()
    {
        // Arrange
        await _host.Start(Token);
        await _host.Step(Token);
        await _host.RefuseWrites(Token);
        await _host.Step(Token);
        await _host.Step(Token);
        await _host.AllowWrites(Token);

        // Act
        await _host.Step(Token, saves: 2);
        await _host.Step(Token);

        // Assert
        await AssertIntervals((_step, true), (_step, false));
    }

    // Nothing is stored yet, so closing has nothing to write and succeeds between the failed inserts.
    [Test]
    public async Task ExecuteAsync_LogsOneWarning_WhenSavesKeepFailing()
    {
        // Arrange
        await _host.Start(Token);
        await _host.RefuseWrites(Token);

        // Act
        await _host.Step(Token);
        await _host.Step(Token, saves: 2);
        await _host.Step(Token);
        await _host.Step(Token, saves: 2);

        // Assert
        AccountingLogs.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
        AccountingLogs[0].GetStructuredStateValue("SqliteErrorCode").ShouldBe("19");
        AssertNoSid();
    }

    // A failed read never reaches the save, so the warning shows that the step is over.
    [Test]
    public async Task ExecuteAsync_KeepsRunning_WhenReadFails()
    {
        // Arrange
        await _host.Start(Token);
        await _host.RefuseReads(Token);
        await _host.Step(Token, saves: 0);
        await WaitForAccountingLogs(1);
        await _host.AllowReads(Token);

        // Act
        await _host.Step(Token, saves: 2);
        await _host.Step(Token);

        // Assert
        _host.IsStopping.ShouldBeFalse();
        await AssertIntervals((_step, false));
        AssertNoSid();
    }

    [Test]
    public async Task ExecuteAsync_LogsAnotherWarning_WhenErrorCodeChanges()
    {
        // Arrange
        await _host.Start(Token);
        await _host.RefuseWrites(Token);
        await _host.Step(Token);
        await _host.AllowWrites(Token);
        await _host.RefuseReads(Token);

        // Act
        await _host.Step(Token);
        await WaitForAccountingLogs(2);

        // Assert
        AccountingLogs.Select(record => record.GetStructuredStateValue("SqliteErrorCode")).ShouldBe(["19", "1"]);
    }

    [Test]
    public async Task ExecuteAsync_LogsAnotherWarning_WhenSameErrorReturnsAnHourLater()
    {
        // Arrange
        await _host.Start(Token);
        await _host.RefuseReads(Token);
        await _host.Step(Token, saves: 0);
        await WaitForAccountingLogs(1);
        await _host.AllowReads(Token);
        await _host.Step(Token, saves: 2);
        await _host.RefuseReads(Token);

        // Act
        _host.Advance(TimeSpan.FromHours(1));
        await WaitForAccountingLogs(2);

        // Assert
        AccountingLogs.Select(record => record.GetStructuredStateValue("SqliteErrorCode")).ShouldBe(["1", "1"]);
    }

    [Test]
    public async Task ExecuteAsync_LogsRecovery_WhenSavingWorksAgain()
    {
        // Arrange
        await _host.Start(Token);
        await _host.RefuseWrites(Token);
        await _host.Step(Token);
        await _host.AllowWrites(Token);

        // Act
        await _host.Step(Token, saves: 2);
        await _host.Step(Token);
        await _host.Step(Token);

        // Assert
        AccountingLogs.Select(record => record.Level).ShouldBe([LogLevel.Warning, LogLevel.Information]);
    }

    [Test]
    public async Task StartAsync_Succeeds_WhenLeftoversCannotBeClosed()
    {
        // Arrange
        await _host.Store(Leftover(), Token);
        await _host.RefuseWrites(Token);

        // Act
        await _host.Start(Token);

        // Assert
        _host.IsStopping.ShouldBeFalse();
        await AssertIntervals((_step, false));
        AssertNoSid();
    }

    [Test]
    public async Task ExecuteAsync_ClosesLeftover_WhenItCouldNotBeClosedAtStart()
    {
        // Arrange
        await _host.Store(Leftover(), Token);
        await _host.RefuseWrites(Token);
        await _host.Start(Token);
        await _host.AllowWrites(Token);

        // Act
        await _host.Step(Token, saves: 2);
        await _host.Step(Token);

        // Assert
        await AssertIntervals((_step, true), (_step, false));
    }

    [Test]
    public async Task StopAsync_Completes_WhenSaveFails()
    {
        // Arrange
        await _host.Start(Token);
        await _host.Step(Token);
        await _host.RefuseWrites(Token);

        // Act
        await _host.Stop(Token);

        // Assert
        await AssertIntervals((_step, false));
        AccountingLogs.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
        AssertNoSid();
    }

    [Test]
    public async Task ExecuteAsync_LogsNoSid_WhenCounting()
    {
        // Arrange
        await _host.Start(Token);

        // Act
        await _host.Step(Token);
        await _host.SyncTime(_serverTime, Zone, Token);
        await _host.Step(Token);
        await _host.Lock(Token);

        // Assert
        AssertNoSid();
        _host.Logs.SelectMany(Texts).ShouldNotContain(text => text.Contains(Zone, StringComparison.Ordinal));
    }

    [Test]
    public async Task StartAsync_ContinuesFromStoredMoment_WhenDeviceClockIsBehind()
    {
        // Arrange
        await _host.StoreClockState(_serverTime, Zone, Token);
        await _host.Start(Token);

        // Act
        await _host.Step(Token);

        // Assert
        var intervals = await _host.Intervals(Token);
        intervals.ShouldHaveSingleItem().StartedAt.ShouldBe(_serverTime);
    }

    [Test]
    public async Task ExecuteAsync_MovesIntervals_WhenServerTimeArrives()
    {
        // Arrange
        await _host.Start(Token);
        await _host.Step(Token);
        await _host.SyncTime(_serverTime, Zone, Token);

        // Act
        await _host.Step(Token);

        // Assert
        var intervals = await _host.Intervals(Token);
        var interval = intervals.ShouldHaveSingleItem();
        interval.StartedAt.ShouldBe(_serverTime - _step);
        interval.Duration.ShouldBe(_step * 2);
        interval.ProvisionalRun.ShouldBeNull();
    }

    [Test]
    public async Task ExecuteAsync_MovesIntervalsOnce_WhenSaveFailedBefore()
    {
        // Arrange
        await _host.Start(Token);
        await _host.Step(Token);
        await _host.SyncTime(_serverTime, Zone, Token);
        await _host.RefuseWrites(Token);
        await _host.Step(Token);
        await _host.AllowWrites(Token);

        // Act
        await _host.Step(Token, saves: 2);
        await _host.Step(Token);

        // Assert
        var intervals = await _host.Intervals(Token);
        intervals.Count.ShouldBe(2);
        intervals[0].StartedAt.ShouldBe(_serverTime - _step);
    }

    // No operation reaches its save while the state cannot be read, so the warning shows that the start is over.
    [Test]
    public async Task StartAsync_Succeeds_WhenClockStateCannotBeRead()
    {
        // Arrange
        await _host.StoreClockState(_serverTime, Zone, Token);
        await _host.RefuseClockReads(Token);

        // Act
        await _host.Start(saves: 0, Token);

        // Assert
        await WaitForAccountingLogs(1);
        _host.IsStopping.ShouldBeFalse();
    }

    [Test]
    public async Task ExecuteAsync_ContinuesFromStoredMoment_WhenClockStateCanBeReadAgain()
    {
        // Arrange
        await _host.StoreClockState(_serverTime, Zone, Token);
        await _host.RefuseClockReads(Token);
        await _host.Start(saves: 0, Token);
        await WaitForAccountingLogs(1);
        await _host.AllowClockReads(Token);
        await _host.Step(Token, saves: 2);

        // Act
        await _host.Step(Token);

        // Assert
        var intervals = await _host.Intervals(Token);
        intervals.ShouldHaveSingleItem().StartedAt.ShouldBe(_serverTime);
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    // Every warning or error of the database library counts too, so a failure cannot flood the log.
    private IReadOnlyList<FakeLogRecord> AccountingLogs =>
        [
            .. _host.Logs.Where(record =>
                record.Category!.EndsWith(".UsageMonitor", StringComparison.Ordinal)
                || (
                    record.Category.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
                    && record.Level >= LogLevel.Warning
                )
            ),
        ];

    private static UsageInterval Leftover() =>
        new(TestSids.SidA, new DateTimeOffset(1999, 1, 1, 0, 0, 0, TimeSpan.Zero), _step);

    private async Task WaitForAccountingLogs(int count)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (AccountingLogs.Count < count)
            await Task.Delay(20, timeout.Token);
    }

    private void AssertNoSid()
    {
        _host.Logs.ShouldNotBeEmpty();
        _host.Logs.SelectMany(Texts).ShouldNotContain(text => text.Contains("S-1-", StringComparison.Ordinal));
    }

    private static IEnumerable<string> Texts(FakeLogRecord record) =>
        [
            record.Message,
            record.Exception?.ToString() ?? string.Empty,
            .. record.StructuredState?.Select(value => value.Value ?? string.Empty) ?? [],
        ];

    private async Task AssertIntervals(params (TimeSpan Duration, bool IsClosed)[] expected)
    {
        var intervals = await _host.Intervals(Token);
        intervals.Select(interval => (interval.Duration, interval.IsClosed)).ShouldBe(expected);
    }
}
