using GameOver.Windows.Application.Sessions;
using GameOver.Windows.Service.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Windows.IntegrationTests.Hosting;

public class SessionMonitorTests
{
    private FakeTimeProvider _time = null!;
    private ISessionTracker _tracker = null!;
    private SemaphoreSlim _refreshed = null!;
    private SessionMonitor _monitor = null!;
    private int _refreshes;

    [SetUp]
    public void SetUp()
    {
        _time = new FakeTimeProvider();
        _refreshes = 0;
        _refreshed = new SemaphoreSlim(0);
        _tracker = Substitute.For<ISessionTracker>();
        _tracker.When(tracker => tracker.Refresh()).Do(_ => CountRefresh());
        var options = new SessionOptions { RefreshInterval = TimeSpan.FromSeconds(30) };
        _monitor = new SessionMonitor(_tracker, Options.Create(options), _time);
    }

    [TearDown]
    public void TearDown()
    {
        _monitor.Dispose();
        _refreshed.Dispose();
    }

    [Test]
    public async Task StartAsync_ReadsSessions_WhenServiceStarts()
    {
        // Act
        await _monitor.StartAsync(Token);

        // Assert
        _refreshes.ShouldBe(1);
    }

    [Test]
    public async Task ExecuteAsync_ReadsSessionsAgain_WhenIntervalPasses()
    {
        // Arrange
        await _monitor.StartAsync(Token);
        await WaitForRefresh();

        // Act
        _time.Advance(TimeSpan.FromSeconds(29));
        var early = _refreshes;
        _time.Advance(TimeSpan.FromSeconds(1));
        await WaitForRefresh();
        _time.Advance(TimeSpan.FromSeconds(30));
        await WaitForRefresh();

        // Assert
        early.ShouldBe(1);
        _refreshes.ShouldBe(3);
    }

    [Test]
    public async Task StopAsync_EndsTimer_WhenServiceStops()
    {
        // Arrange
        await _monitor.StartAsync(Token);

        // Act
        await _monitor.StopAsync(Token);
        _time.Advance(TimeSpan.FromMinutes(5));

        // Assert
        _monitor.ExecuteTask!.IsCompletedSuccessfully.ShouldBeTrue();
        _refreshes.ShouldBe(1);
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private void CountRefresh()
    {
        Interlocked.Increment(ref _refreshes);
        _refreshed.Release();
    }

    private async Task WaitForRefresh()
    {
        var refreshed = await _refreshed.WaitAsync(TimeSpan.FromSeconds(5), Token);
        refreshed.ShouldBeTrue();
    }
}
