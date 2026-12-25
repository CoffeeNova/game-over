using GameOver.Windows.Application.Accounting;
using GameOver.Windows.Application.Data;
using GameOver.Windows.Application.Time;
using GameOver.Windows.Domain.Accounting;
using GameOver.Windows.Domain.Time;
using GameOver.Windows.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using static GameOver.Windows.IntegrationTests.Support.TestSids;

namespace GameOver.Windows.IntegrationTests.Accounting;

public class UsageRecorderTests
{
    private static readonly DateTimeOffset _now = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static readonly TimeSpan _step = TimeSpan.FromSeconds(5);

    private TempFolder _folder = null!;
    private LocalDatabase _database = null!;
    private FakeUsageMeter _meter = null!;
    private FakeTimeProvider _time = null!;
    private IUptimeClock _uptime = null!;
    private TimeSpan _elapsed;
    private ServiceClock _clock = null!;

    [SetUp]
    public async Task SetUp()
    {
        _folder = new TempFolder();
        _database = await LocalDatabase.Migrate(_folder.Path, Token);
        _meter = new FakeUsageMeter();
        _time = new FakeTimeProvider(_now);
        _elapsed = TimeSpan.FromHours(1);
        _uptime = Substitute.For<IUptimeClock>();
        _uptime.Elapsed.Returns(_ => _elapsed);
        _clock = new ServiceClock(_time, _uptime, new FakeLogger<ServiceClock>());
        await _database.Store([new ControlledAccount(SidA), new ControlledAccount(SidB)], Token);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _database.DisposeAsync();
        _folder.Dispose();
    }

    [Test]
    public async Task Record_CreatesNoInterval_WhenAccountStartsCounting()
    {
        // Act
        await Record(new Counting(SidA, null));

        // Assert
        var intervals = await _database.Intervals(Token);
        intervals.ShouldBeEmpty();
    }

    [Test]
    public async Task Record_CreatesInterval_WhenFirstGapIsCounted()
    {
        // Act
        await Record(new Counting(SidA, _step));

        // Assert
        var intervals = await _database.Intervals(Token);
        var interval = intervals.ShouldHaveSingleItem();
        interval.Sid.ShouldBe(SidA);
        interval.StartedAt.ShouldBe(_now - _step);
        interval.Duration.ShouldBe(_step);
        interval.IsClosed.ShouldBeFalse();
    }

    [Test]
    public async Task Record_ExtendsOpenInterval_WhenAccountStillCounts()
    {
        // Arrange
        await Record(new Counting(SidA, _step));

        // Act
        await Record(new Counting(SidA, _step));

        // Assert
        await AssertSingle(_step * 2, isClosed: false);
    }

    [Test]
    public async Task Record_KeepsIntervalOpen_WhenGapIsZero()
    {
        // Arrange
        await Record(new Counting(SidA, _step));

        // Act
        await Record(new Counting(SidA, TimeSpan.Zero));

        // Assert
        await AssertSingle(_step, isClosed: false);
    }

    [Test]
    public async Task Record_CreatesNoInterval_WhenGapIsZero()
    {
        // Act
        await Record(new Counting(SidA, TimeSpan.Zero));

        // Assert
        var intervals = await _database.Intervals(Token);
        intervals.ShouldBeEmpty();
    }

    [Test]
    public async Task Record_ClosesInterval_WhenAccountStopsCounting()
    {
        // Arrange
        await Record(new Counting(SidA, _step));

        // Act
        await Record(new NotCounting());

        // Assert
        await AssertSingle(_step, isClosed: true);
    }

    [Test]
    public async Task Record_ClosesInterval_WhenGapWasDropped()
    {
        // Arrange
        await Record(new Counting(SidA, _step));

        // Act
        await Record(new Counting(SidA, null));

        // Assert
        await AssertSingle(_step, isClosed: true);
    }

    [Test]
    public async Task Record_ClosesInterval_WhenAccountIsNoLongerControlled()
    {
        // Arrange
        await Record(new Counting(SidA, _step));
        await _database.Execute("DELETE FROM controlled_accounts", Token);

        // Act
        await Record(new Counting(SidA, _step));

        // Assert
        await AssertSingle(_step, isClosed: true);
    }

    [Test]
    public async Task Record_ClosesInterval_WhenStateIsUnknown()
    {
        // Arrange
        await Record(new Counting(SidA, _step));

        // Act
        await Record(new SessionsUnknown());

        // Assert
        await AssertSingle(_step, isClosed: true);
    }

    [Test]
    public async Task Record_ClosesIntervalOfOtherAccount_WhenAnotherAccountCounts()
    {
        // Arrange
        await Record(new Counting(SidA, _step));

        // Act
        await Record(new Counting(SidB, _step));

        // Assert
        var intervals = await _database.Intervals(Token);
        intervals.Single(interval => interval.Sid == SidA).IsClosed.ShouldBeTrue();
        intervals.Single(interval => interval.Sid == SidB).IsClosed.ShouldBeFalse();
    }

    [Test]
    public async Task Record_StartsNewInterval_WhenOpenOneReachedFiveMinutes()
    {
        // Arrange
        await _database.Store([new UsageInterval(SidA, _now, TimeSpan.FromSeconds(295))], Token);
        await Record(new Counting(SidA, _step));

        // Act
        await Record(new Counting(SidA, _step));

        // Assert
        var intervals = await _database.Intervals(Token);
        intervals.Single(interval => interval.IsClosed).Duration.ShouldBe(TimeSpan.FromMinutes(5));
        intervals.Single(interval => !interval.IsClosed).Duration.ShouldBe(_step);
    }

    [Test]
    public async Task Record_StartsIntervalAtServiceTime_WhenDeviceClockChanged()
    {
        // Arrange
        await Record(new Counting(SidA, _step));
        _time.AdjustTime(_now.AddHours(-3));

        // Act
        await Record(new Counting(SidA, _step));

        // Assert
        await AssertSingle(_step * 2, isClosed: false);
        var intervals = await _database.Intervals(Token);
        intervals.Single().StartedAt.ShouldBe(_now - _step);
    }

    [Test]
    public async Task Record_MarksInterval_WhenTimeIsUnverified()
    {
        // Act
        await Record(new Counting(SidA, _step));

        // Assert
        var intervals = await _database.Intervals(Token);
        intervals.ShouldHaveSingleItem().ProvisionalRun.ShouldBe(_clock.Read().RunId);
    }

    [Test]
    public async Task Record_LeavesIntervalUnmarked_WhenTimeIsVerified()
    {
        // Arrange
        Synchronize(_now);

        // Act
        await Record(new Counting(SidA, _step));

        // Assert
        var intervals = await _database.Intervals(Token);
        intervals.ShouldHaveSingleItem().ProvisionalRun.ShouldBeNull();
    }

    [Test]
    public async Task Record_MovesIntervalsOfRun_WhenServerTimeArrives()
    {
        // Arrange
        await Record(new Counting(SidA, _step));
        await Record(new NotCounting());
        await Record(new Counting(SidB, _step));
        Synchronize(_now.AddDays(-1));

        // Act
        await Record(new Counting(SidB, _step));

        // Assert
        var moved = _now.AddDays(-1) - _step;
        await AssertStarts((moved, null), (moved, null));
        var intervals = await _database.Intervals(Token);
        intervals.Single(interval => !interval.IsClosed).Duration.ShouldBe(_step * 2);
    }

    [Test]
    public async Task Record_MovesIntervalsOnce_WhenStepsFollow()
    {
        // Arrange
        await Record(new Counting(SidA, _step));
        Synchronize(_now.AddDays(-1));
        await Record(new Counting(SidA, _step));

        // Act
        await Record(new Counting(SidA, _step));

        // Assert
        await AssertStarts((_now.AddDays(-1) - _step, null));
    }

    [Test]
    public async Task Record_KeepsIntervals_WhenTheyBelongToEarlierRun()
    {
        // Arrange
        var earlierRun = Guid.NewGuid();
        await _database.Store([new UsageInterval(SidA, _now, _step, earlierRun)], Token);
        Synchronize(_now.AddDays(-1));

        // Act
        await Record(new NotCounting());

        // Assert
        await AssertStarts((_now, earlierRun));
    }

    [Test]
    public async Task Record_KeepsIntervals_WhenTheyWereRecordedVerified()
    {
        // Arrange
        Synchronize(_now.AddDays(-1));
        await Record(new Counting(SidA, _step));

        // Act
        await Record(new Counting(SidA, _step));

        // Assert
        await AssertStarts((_now.AddDays(-1) - _step, null));
    }

    [Test]
    public async Task CloseOpen_MovesIntervalsOfRun_WhenServerTimeArrivedBeforeStop()
    {
        // Arrange
        await Record(new Counting(SidA, _step));
        Synchronize(_now.AddDays(-1));

        // Act
        await Run(recorder => recorder.CloseOpen(Token));

        // Assert
        await AssertStarts((_now.AddDays(-1) - _step, null));
        await AssertSingle(_step, isClosed: true);
    }

    [Test]
    public async Task Record_RemembersNow_WhenOneMinutePassed()
    {
        // Arrange
        await Record(new NotCounting());
        _elapsed += TimeSpan.FromMinutes(1);

        // Act
        await Record(new NotCounting());

        // Assert
        var state = await ClockState();
        state.LastKnownAt.ShouldBe(_now.AddMinutes(1));
    }

    [Test]
    public async Task Start_ClosesLeftoversAndRestoresClock_WhenServiceStarts()
    {
        // Arrange
        await _database.Store([new UsageInterval(SidA, _now, _step)], Token);
        await _database.Execute("UPDATE clock_state SET last_known_at = '2027-01-02 03:04:05+00:00'", Token);

        // Act
        await Run(recorder => recorder.Start(Token));

        // Assert
        await AssertSingle(_step, isClosed: true);
        _clock.Read().Now.ShouldBe(new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.Zero));
    }

    [Test]
    public async Task CloseOpen_ClosesEveryOpenInterval_WhenSeveralAreOpen()
    {
        // Arrange
        await _database.Store([new UsageInterval(SidA, _now, _step), new UsageInterval(SidB, _now, _step)], Token);

        // Act
        await Run(recorder => recorder.CloseOpen(Token));

        // Assert
        var intervals = await _database.Intervals(Token);
        intervals.Count.ShouldBe(2);
        intervals.ShouldAllBe(interval => interval.IsClosed && interval.Duration == _step);
    }

    [Test]
    public async Task CloseOpen_ResetsMeter_WhenCalled()
    {
        // Act
        await Run(recorder => recorder.CloseOpen(Token));

        // Assert
        _meter.Resets.ShouldBe(1);
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private Task Record(UsageReading reading)
    {
        _meter.Next = reading;
        return Run(recorder => recorder.Record(Token));
    }

    // One operation, as the service runs it: a scope of its own, saved at the end.
    private async Task Run(Func<UsageRecorder, Task> operation)
    {
        await using var scope = _database.CreateScope();
        var services = scope.ServiceProvider;
        await operation(
            new UsageRecorder(
                _meter,
                services.GetRequiredService<IRepository<ControlledAccount>>(),
                services.GetRequiredService<IRepository<UsageInterval>>(),
                _clock,
                new TimeKeeping(_clock, services.GetRequiredService<IRepository<ClockState>>())
            )
        );
        await services.GetRequiredService<IUnitOfWork>().SaveChanges(Token);
    }

    // The time zone does not matter for recording.
    private void Synchronize(DateTimeOffset serverTime) => _clock.Synchronize(serverTime, "Europe/Berlin");

    private async Task<ClockState> ClockState()
    {
        await using var scope = _database.CreateScope();
        var states = scope.ServiceProvider.GetRequiredService<IRepository<ClockState>>();
        var state = await states.GetById(GameOver.Windows.Domain.Time.ClockState.SingleId, Token);
        return state.ShouldNotBeNull();
    }

    private async Task AssertStarts(params (DateTimeOffset StartedAt, Guid? Run)[] expected)
    {
        var intervals = await _database.Intervals(Token);
        intervals.Select(interval => (interval.StartedAt, interval.ProvisionalRun)).ShouldBe(expected);
    }

    private async Task AssertSingle(TimeSpan duration, bool isClosed)
    {
        var intervals = await _database.Intervals(Token);
        var interval = intervals.ShouldHaveSingleItem();
        interval.Duration.ShouldBe(duration);
        interval.IsClosed.ShouldBe(isClosed);
    }
}
