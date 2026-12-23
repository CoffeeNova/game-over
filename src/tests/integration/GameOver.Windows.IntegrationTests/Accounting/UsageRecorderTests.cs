using GameOver.Windows.Application.Accounting;
using GameOver.Windows.Application.Data;
using GameOver.Windows.Domain.Accounting;
using GameOver.Windows.Infrastructure.Data;
using GameOver.Windows.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Windows.IntegrationTests.Accounting;

public class UsageRecorderTests
{
    private static readonly DateTimeOffset _now = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static readonly TimeSpan _step = TimeSpan.FromSeconds(5);

    private TempFolder _folder = null!;
    private LocalDatabase _database = null!;
    private FakeUsageMeter _meter = null!;
    private FakeTimeProvider _time = null!;

    private const string SidA = "S-1-5-21-1-1-1-1001";
    private const string SidB = "S-1-5-21-1-1-1-1002";

    [SetUp]
    public async Task SetUp()
    {
        _folder = new TempFolder();
        _database = await LocalDatabase.Migrate(_folder.Path, Token);
        _meter = new FakeUsageMeter();
        _time = new FakeTimeProvider(_now);
        await Store(new ControlledAccount(SidA), new ControlledAccount(SidB));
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
        var status = await Record(Counting(SidA, null));

        // Assert
        status.ShouldBe(AccountingStatus.Counting);
        var intervals = await Intervals();
        intervals.ShouldBeEmpty();
    }

    [Test]
    public async Task Record_CreatesInterval_WhenFirstGapIsCounted()
    {
        // Act
        await Record(Counting(SidA, _step));

        // Assert
        var intervals = await Intervals();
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
        await Record(Counting(SidA, _step));

        // Act
        await Record(Counting(SidA, _step));

        // Assert
        await AssertSingle(_step * 2, isClosed: false);
    }

    [Test]
    public async Task Record_KeepsIntervalOpen_WhenGapIsZero()
    {
        // Arrange
        await Record(Counting(SidA, _step));

        // Act
        await Record(Counting(SidA, TimeSpan.Zero));

        // Assert
        await AssertSingle(_step, isClosed: false);
    }

    [Test]
    public async Task Record_CreatesNoInterval_WhenGapIsZero()
    {
        // Act
        await Record(Counting(SidA, TimeSpan.Zero));

        // Assert
        var intervals = await Intervals();
        intervals.ShouldBeEmpty();
    }

    [Test]
    public async Task Record_ClosesInterval_WhenAccountStopsCounting()
    {
        // Arrange
        await Record(Counting(SidA, _step));

        // Act
        var status = await Record(new UsageReading(AccountingStatus.NotCounting, null, null));

        // Assert
        status.ShouldBe(AccountingStatus.NotCounting);
        await AssertSingle(_step, isClosed: true);
    }

    [Test]
    public async Task Record_ClosesInterval_WhenGapWasDropped()
    {
        // Arrange
        await Record(Counting(SidA, _step));

        // Act
        await Record(Counting(SidA, null));

        // Assert
        await AssertSingle(_step, isClosed: true);
    }

    [Test]
    public async Task Record_ClosesInterval_WhenAccountIsNoLongerControlled()
    {
        // Arrange
        await Record(Counting(SidA, _step));
        await _database.Execute("DELETE FROM controlled_accounts", Token);

        // Act
        await Record(Counting(SidA, _step));

        // Assert
        await AssertSingle(_step, isClosed: true);
    }

    [Test]
    public async Task Record_ClosesInterval_WhenStateIsUnknown()
    {
        // Arrange
        await Record(Counting(SidA, _step));

        // Act
        var status = await Record(new UsageReading(AccountingStatus.SessionsUnknown, null, null));

        // Assert
        status.ShouldBe(AccountingStatus.SessionsUnknown);
        await AssertSingle(_step, isClosed: true);
    }

    [Test]
    public async Task Record_ClosesIntervalOfOtherAccount_WhenAnotherAccountCounts()
    {
        // Arrange
        await Record(Counting(SidA, _step));

        // Act
        await Record(Counting(SidB, _step));

        // Assert
        var intervals = await Intervals();
        intervals.Single(interval => interval.Sid == SidA).IsClosed.ShouldBeTrue();
        intervals.Single(interval => interval.Sid == SidB).IsClosed.ShouldBeFalse();
    }

    [Test]
    public async Task Record_StartsNewInterval_WhenOpenOneReachedFiveMinutes()
    {
        // Arrange
        await Store(new UsageInterval(SidA, _now, TimeSpan.FromSeconds(295)));
        await Record(Counting(SidA, _step));

        // Act
        await Record(Counting(SidA, _step));

        // Assert
        var intervals = await Intervals();
        intervals.Single(interval => interval.IsClosed).Duration.ShouldBe(TimeSpan.FromMinutes(5));
        intervals.Single(interval => !interval.IsClosed).Duration.ShouldBe(_step);
    }

    [Test]
    public async Task Record_KeepsDuration_WhenWallClockJumpsBack()
    {
        // Arrange
        await Record(Counting(SidA, _step));
        _time.AdjustTime(_now.AddHours(-3));

        // Act
        await Record(Counting(SidA, _step));

        // Assert
        await AssertSingle(_step * 2, isClosed: false);
        var intervals = await Intervals();
        intervals.Single().StartedAt.ShouldBe(_now - _step);
    }

    [Test]
    public async Task CloseOpen_ClosesEveryOpenInterval_WhenSeveralAreOpen()
    {
        // Arrange
        await Store(new UsageInterval(SidA, _now, _step), new UsageInterval(SidB, _now, _step));

        // Act
        await Run(recorder => recorder.CloseOpen(Token));

        // Assert
        var intervals = await Intervals();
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

    private static UsageReading Counting(string sid, TimeSpan? gap) => new(AccountingStatus.Counting, sid, gap);

    private async Task<AccountingStatus> Record(UsageReading reading)
    {
        _meter.Next = reading;
        AccountingStatus status = default;
        await Run(async recorder => status = await recorder.Record(Token));
        return status;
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
                _time
            )
        );
        await services.GetRequiredService<IUnitOfWork>().SaveChanges(Token);
    }

    private async Task Store(params object[] aggregates)
    {
        await using var scope = _database.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        context.AddRange(aggregates);
        await context.SaveChangesAsync(Token);
    }

    private async Task<IReadOnlyList<UsageInterval>> Intervals()
    {
        await using var scope = _database.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        return await context.Set<UsageInterval>().AsNoTracking().ToListAsync(Token);
    }

    private async Task AssertSingle(TimeSpan duration, bool isClosed)
    {
        var intervals = await Intervals();
        var interval = intervals.ShouldHaveSingleItem();
        interval.Duration.ShouldBe(duration);
        interval.IsClosed.ShouldBe(isClosed);
    }
}
