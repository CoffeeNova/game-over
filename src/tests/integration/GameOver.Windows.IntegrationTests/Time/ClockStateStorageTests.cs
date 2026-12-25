using GameOver.Windows.Application.Data;
using GameOver.Windows.Application.Time;
using GameOver.Windows.Domain.Time;
using GameOver.Windows.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Windows.IntegrationTests.Time;

public class ClockStateStorageTests
{
    private static readonly DateTimeOffset _now = new(2027, 1, 3, 10, 0, 0, TimeSpan.Zero);

    private const string Zone = "Europe/Berlin";

    private TempFolder _folder = null!;
    private LocalDatabase _database = null!;

    [SetUp]
    public async Task SetUp()
    {
        _folder = new TempFolder();
        _database = await LocalDatabase.Migrate(_folder.Path, Token);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _database.DisposeAsync();
        _folder.Dispose();
    }

    [Test]
    public async Task Restore_RestoresTimeZoneAndMoment_WhenServiceRestarts()
    {
        // Arrange
        await Run(Clock(_now), keeping => keeping.Synchronize(_now, Zone, Token));
        var restarted = Clock(_now.AddYears(-1));

        // Act
        await Run(restarted, keeping => keeping.Restore(Token));

        // Assert
        var reading = restarted.Read();
        reading.Now.ShouldBe(_now);
        reading.TimeZoneId.ShouldBe(Zone);
        reading.IsVerified.ShouldBeFalse();
    }

    [Test]
    public async Task Restore_ChangesNothing_WhenDatabaseIsNew()
    {
        // Arrange
        var clock = Clock(_now);

        // Act
        await Run(clock, keeping => keeping.Restore(Token));

        // Assert
        var reading = clock.Read();
        reading.Now.ShouldBe(_now);
        reading.TimeZoneId.ShouldBeNull();
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    // The uptime stands still, so the time of the clock does not move during a test.
    private static ServiceClock Clock(DateTimeOffset deviceTime) =>
        new(new FakeTimeProvider(deviceTime), Substitute.For<IUptimeClock>(), new FakeLogger<ServiceClock>());

    // One operation, as the service runs it: a scope of its own, saved at the end.
    private async Task Run(IServiceClock clock, Func<TimeKeeping, Task> operation)
    {
        await using var scope = _database.CreateScope();
        var services = scope.ServiceProvider;
        await operation(new TimeKeeping(clock, services.GetRequiredService<IRepository<ClockState>>()));
        await services.GetRequiredService<IUnitOfWork>().SaveChanges(Token);
    }
}
