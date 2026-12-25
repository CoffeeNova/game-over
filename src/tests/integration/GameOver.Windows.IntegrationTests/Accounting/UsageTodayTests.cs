using GameOver.Windows.Application.Accounting;
using GameOver.Windows.Application.Data;
using GameOver.Windows.Application.Time;
using GameOver.Windows.Domain.Accounting;
using GameOver.Windows.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using static GameOver.Windows.IntegrationTests.Support.TestSids;

namespace GameOver.Windows.IntegrationTests.Accounting;

public class UsageTodayTests
{
    // 2027-01-04 at 10:00 in Berlin.
    private static readonly DateTimeOffset _now = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);

    // 2027-01-03 at 23:58 in Berlin.
    private static readonly DateTimeOffset _beforeMidnight = new(2027, 1, 3, 22, 58, 0, TimeSpan.Zero);
    private static readonly TimeSpan _fiveMinutes = TimeSpan.FromMinutes(5);

    private TempFolder _folder = null!;
    private LocalDatabase _database = null!;
    private TimeSpan _uptime;
    private ServiceClock _clock = null!;

    [SetUp]
    public async Task SetUp()
    {
        _folder = new TempFolder();
        _database = await LocalDatabase.Migrate(_folder.Path, Token);
        _uptime = TimeSpan.FromHours(1);
        var uptime = Substitute.For<IUptimeClock>();
        uptime.Elapsed.Returns(_ => _uptime);
        _clock = new ServiceClock(new FakeTimeProvider(_now), uptime, new FakeLogger<ServiceClock>());
        _clock.Synchronize(_now, "Europe/Berlin");
    }

    [TearDown]
    public async Task TearDown()
    {
        await _database.DisposeAsync();
        _folder.Dispose();
    }

    [Test]
    public async Task Get_SumsOnlyToday_WhenIntervalCrossesMidnight()
    {
        // Arrange
        await Store(Closed(SidA, _beforeMidnight), Closed(SidA, _now));

        // Act
        var result = await Get(SidA);

        // Assert
        var usage = result.Value.ShouldBeOfType<DayUsage>();
        usage.Counted.ShouldBe(TimeSpan.FromMinutes(8));
        usage.Day.Date.ShouldBe(new DateOnly(2027, 1, 4));
        usage.IsVerified.ShouldBeTrue();
    }

    [Test]
    public async Task Get_IncludesOpenInterval_WhenAccountIsCounting()
    {
        // Arrange
        await Store(new UsageInterval(SidA, _now, _fiveMinutes));

        // Act
        var result = await Get(SidA);

        // Assert
        result.Value.ShouldBeOfType<DayUsage>().Counted.ShouldBe(_fiveMinutes);
    }

    [Test]
    public async Task Get_IgnoresOtherAccounts_WhenTheyWereUsedToday()
    {
        // Arrange
        await Store(Closed(SidA, _now), Closed(SidB, _now));

        // Act
        var result = await Get(SidA);

        // Assert
        result.Value.ShouldBeOfType<DayUsage>().Counted.ShouldBe(_fiveMinutes);
    }

    [Test]
    public async Task Get_ReturnsZero_WhenNothingWasRecorded()
    {
        // Act
        var result = await Get(SidA);

        // Assert
        result.Value.ShouldBeOfType<DayUsage>().Counted.ShouldBe(TimeSpan.Zero);
    }

    [Test]
    public async Task Get_ReturnsNewDay_WhenMidnightPasses()
    {
        // Arrange
        await Store(Closed(SidA, _now));
        _uptime += TimeSpan.FromHours(14);

        // Act
        var result = await Get(SidA);

        // Assert
        var usage = result.Value.ShouldBeOfType<DayUsage>();
        usage.Day.Date.ShouldBe(new DateOnly(2027, 1, 5));
        usage.Counted.ShouldBe(TimeSpan.Zero);
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static UsageInterval Closed(string sid, DateTimeOffset startedAt)
    {
        var interval = new UsageInterval(sid, startedAt, _fiveMinutes);
        interval.Close();
        return interval;
    }

    private Task Store(params UsageInterval[] intervals) => _database.Store([.. intervals], Token);

    private async Task<UsageTodayResult> Get(string sid)
    {
        await using var scope = _database.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<UsageInterval>>();
        return await new UsageToday(repository, _clock).Get(sid, Token);
    }
}
