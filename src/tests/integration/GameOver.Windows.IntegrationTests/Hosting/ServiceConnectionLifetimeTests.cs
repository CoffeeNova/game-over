using GameOver.Windows.Application.Sessions;
using GameOver.Windows.Service.Hosting;
using Microsoft.Extensions.Hosting;

namespace GameOver.Windows.IntegrationTests.Hosting;

public class ServiceConnectionLifetimeTests
{
    private FakeServiceConnection _connection = null!;
    private ISessionTracker _tracker = null!;
    private IHostApplicationLifetime _application = null!;
    private ServiceConnectionLifetime _lifetime = null!;

    [SetUp]
    public void SetUp()
    {
        _connection = new FakeServiceConnection();
        _tracker = Substitute.For<ISessionTracker>();
        _application = Substitute.For<IHostApplicationLifetime>();
        _lifetime = new ServiceConnectionLifetime(_connection, _tracker, _application);
    }

    [TearDown]
    public void TearDown() => _connection.Dispose();

    [Test]
    public async Task WaitForStartAsync_RefreshesTracker_WhenSessionChanges()
    {
        // Act
        await _lifetime.WaitForStartAsync(Token);
        _connection.ChangeSession();

        // Assert
        _tracker.Received(1).Refresh();
    }

    [Test]
    public async Task WaitForStartAsync_StopsApplication_WhenStopIsRequested()
    {
        // Act
        await _lifetime.WaitForStartAsync(Token);
        _connection.RequestStop();

        // Assert
        _application.Received(1).StopApplication();
    }

    [Test]
    public async Task WaitForStartAsync_StopsApplication_WhenStopWasRequestedBefore()
    {
        // Arrange
        _connection.RequestStop();

        // Act
        await _lifetime.WaitForStartAsync(Token);

        // Assert
        _application.Received(1).StopApplication();
    }

    [Test]
    public async Task StopAsync_EndsRefreshing_WhenHostStops()
    {
        // Arrange
        await _lifetime.WaitForStartAsync(Token);

        // Act
        await _lifetime.StopAsync(Token);
        _connection.ChangeSession();

        // Assert
        _tracker.DidNotReceive().Refresh();
        _connection.Calls.ShouldBeEmpty();
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;
}
