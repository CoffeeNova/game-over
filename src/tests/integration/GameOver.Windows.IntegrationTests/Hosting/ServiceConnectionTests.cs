using GameOver.Windows.Service.Hosting;

namespace GameOver.Windows.IntegrationTests.Hosting;

// OnSessionChange and OnShutdown run only under the service control manager: the manual checklists cover them.
public class ServiceConnectionTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(5);

    [Test]
    public void Constructor_AcceptsSessionChangesAndShutdown_WhenConnectionIsCreated()
    {
        // Act
        using var connection = Create(TimeSpan.FromMinutes(1));

        // Assert
        connection.CanHandleSessionChangeEvent.ShouldBeTrue();
        connection.CanShutdown.ShouldBeTrue();
    }

    [Test]
    public async Task Connect_Throws_WhenProcessWasNotStartedByServiceManager()
    {
        // Arrange
        using var connection = Create(TimeSpan.FromMinutes(1));

        // Act and Assert
        await Should.ThrowAsync<InvalidOperationException>(() => connection.Connect().WaitAsync(_patience, Token));
    }

    [Test]
    public async Task Stop_RequestsStopAndWaits_WhenServiceIsStopped()
    {
        // Arrange
        using var connection = Create(TimeSpan.FromMinutes(1));

        // Act
        var stop = Task.Run(connection.Stop, Token);
        await WaitForStopRequest(connection, Token);
        var stoppedEarly = stop.IsCompleted;
        _ = connection.ReportStopped();
        await stop.WaitAsync(_patience, Token);

        // Assert
        stoppedEarly.ShouldBeFalse();
    }

    [Test]
    public async Task ReportStopped_ReleasesStop_WhenStopWasRequested()
    {
        // Arrange
        using var connection = Create(TimeSpan.FromMinutes(1));
        var stop = Task.Run(connection.Stop, Token);
        await WaitForStopRequest(connection, Token);

        // Act
        // Without a dispatcher the returned task never completes.
        _ = connection.ReportStopped();
        await stop.WaitAsync(_patience, Token);

        // Assert
        stop.IsCompletedSuccessfully.ShouldBeTrue();
    }

    [Test]
    public async Task Stop_Returns_WhenEndIsNotReportedInTime()
    {
        // Arrange
        using var connection = Create(TimeSpan.FromMilliseconds(50));

        // Act
        await Task.Run(connection.Stop, Token).WaitAsync(_patience, Token);

        // Assert
        connection.StopRequested.IsCancellationRequested.ShouldBeTrue();
    }

    [Test]
    public void WaitUntilRunning_Returns_WhenServiceIsNotInstalled()
    {
        // Arrange
        using var connection = Create(TimeSpan.FromMinutes(1));

        // Act and Assert
        Should.NotThrow(connection.WaitUntilRunning);
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    // AutoLog off: an elevated run would otherwise create an Event Log source for each random name.
    private static ServiceConnection Create(TimeSpan stopTimeout) =>
        new($"GameOverTest-{Guid.NewGuid():N}", stopTimeout) { AutoLog = false };

    private static async Task WaitForStopRequest(ServiceConnection connection, CancellationToken cancellationToken)
    {
        var requested = new TaskCompletionSource();
        await using var registration = connection.StopRequested.Register(requested.SetResult);
        await requested.Task.WaitAsync(_patience, cancellationToken);
    }
}
