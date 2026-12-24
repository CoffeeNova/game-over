using GameOver.Windows.Application.Security;
using GameOver.Windows.Application.Sessions;
using GameOver.Windows.Application.Storage;
using GameOver.Windows.Service.Bootstrap;
using GameOver.Windows.Service.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.IntegrationTests.Hosting;

[NonParallelizable]
public class ServiceRunnerTests
{
    private ServiceHostFolders _folders = null!;
    private StartupFiles _startup = null!;
    private FakeServiceConnection _connection = null!;
    private FakeLogger _logger = null!;

    private const string Dispose = "Dispose";
    private const string CreateHostCall = "CreateHost";
    private const string FailureMessage = "boom";

    [SetUp]
    public void SetUp()
    {
        _folders = new ServiceHostFolders();
        _startup = new StartupFiles(_folders.Paths);
        _connection = new FakeServiceConnection();
        _logger = new FakeLogger();
    }

    [TearDown]
    public void TearDown()
    {
        _connection.Dispose();
        _folders.Dispose();
    }

    [Test]
    public async Task Run_ConnectsBeforeCreatingHost_WhenServiceStarts()
    {
        // Act
        await Run(() =>
        {
            _connection.Calls.Add(CreateHostCall);
            throw new InvalidOperationException(FailureMessage);
        });

        // Assert
        _connection.Calls.Take(2).ShouldBe([nameof(IServiceConnection.Connect), CreateHostCall]);
    }

    [Test]
    public async Task Run_CreatesNoHost_WhenConnectionFails()
    {
        // Arrange
        var failure = new InvalidOperationException("not connected");
        using var connection = new FakeServiceConnection { ConnectFailure = failure };
        var created = false;

        // Act
        var exitCode = await ServiceRunner.Run(
            connection,
            () =>
            {
                created = true;
                return CreateServiceHost();
            },
            _logger
        );

        // Assert
        created.ShouldBeFalse();
        AssertFailure(exitCode, connection).ShouldBeSameAs(failure);
    }

    [Test]
    public async Task Run_ReturnsOne_WhenDataRootIsRejected()
    {
        // Arrange
        _startup.UseSecurity(new FolderSecurity(OwnerIsTrusted: false, IsProtected: true));

        // Act
        var exitCode = await Run(CreateServiceHost);

        // Assert
        AssertFailure(exitCode).ShouldBeOfType<InvalidOperationException>().Message.ShouldContain("foreign owner");
    }

    [Test]
    public async Task Run_ReturnsOne_WhenAnotherInstanceHoldsTheLock()
    {
        // Arrange
        _startup.Files.OpenExclusively(_startup.LockFile).Returns((IDisposable?)null);

        // Act
        var exitCode = await Run(CreateServiceHost);

        // Assert
        AssertFailure(exitCode)
            .ShouldBeOfType<InvalidOperationException>()
            .Message.ShouldBe("Another GameOver service instance is running.");
    }

    [Test]
    public async Task Run_ReturnsOne_WhenMachineSettingsAreInvalid()
    {
        // Arrange
        await _folders.WriteMachineSettings("{", Token);

        // Act
        var exitCode = await Run(CreateServiceHost);

        // Assert
        AssertFailure(exitCode).ShouldBeOfType<InvalidDataException>();
    }

    [Test]
    public async Task Run_ReturnsOne_WhenHostStartFails()
    {
        // Arrange
        await _folders.WriteAppSettings("{}", Token);

        // Act
        var exitCode = await Run(CreateServiceHost);

        // Assert
        AssertFailure(exitCode).ShouldBeOfType<OptionsValidationException>().Message.ShouldContain("Server:BaseUrl");
    }

    [Test]
    public async Task Run_ReturnsOne_WhenBackgroundServiceThrows()
    {
        // Arrange
        var failure = new InvalidOperationException(FailureMessage);
        using var service = new ThrowingBackgroundService(failure);

        // Act
        var exitCode = await Run(() => CreateTestHost(service));

        // Assert
        AssertFailure(exitCode).ShouldBeSameAs(failure);
    }

    [Test]
    public async Task Run_ReturnsOne_WhenHostEndsWithoutRequest()
    {
        // Act
        var exitCode = await Run(CreateHostThatEndsItself);

        // Assert
        AssertFailure(exitCode).ShouldBeNull();
    }

    [Test]
    public async Task Run_ThrowsWithoutReportingStopped_WhenLoggerThrows()
    {
        // Arrange
        var logger = new ThrowingLogger();

        // Act
        var run = () =>
            ServiceRunner.Run(_connection, () => throw new InvalidOperationException(FailureMessage), logger);

        // Assert
        var exception = await run.ShouldThrowAsync<IOException>();
        exception.Message.ShouldBe(ThrowingLogger.Message);
        _connection.Calls.ShouldNotContain(nameof(IServiceConnection.ReportStopped));
    }

    [Test]
    public async Task Run_ReportsStopped_WhenLoggerThrowsDuringRequestedStop()
    {
        // Arrange
        var service = new ScriptedService { Stop = _ => throw new InvalidOperationException(FailureMessage) };

        // Act
        var run = () =>
            ServiceRunner.Run(
                _connection,
                () => CreateTestHost(service, _ => _connection.RequestStop()),
                new ThrowingLogger()
            );

        // Assert
        var exception = await run.ShouldThrowAsync<IOException>();
        exception.Message.ShouldBe(ThrowingLogger.Message);
        _connection.Calls.ShouldContain(nameof(IServiceConnection.ReportStopped));
    }

    [Test]
    public async Task Run_ReportsStopped_WhenStopIsRequested()
    {
        // Act
        var exitCode = await Run(() => CreateTestHost(new ScriptedService(), _ => _connection.RequestStop()));

        // Assert
        AssertStopped(exitCode);
        _logger.Collector.GetSnapshot().ShouldBeEmpty();
    }

    [Test]
    public async Task Run_ReportsStopped_WhenStopIsRequestedDuringStart()
    {
        // Arrange
        var service = new ScriptedService { Start = RequestStopAndWait };

        // Act
        var exitCode = await Run(() => CreateTestHost(service));

        // Assert
        AssertStopped(exitCode);
        _logger.Collector.GetSnapshot().ShouldBeEmpty();
    }

    [Test]
    public async Task Run_ReportsStopped_WhenHostFailsDuringRequestedStop()
    {
        // Arrange
        var failure = new InvalidOperationException(FailureMessage);
        var service = new ScriptedService { Stop = _ => throw failure };

        // Act
        var exitCode = await Run(() => CreateTestHost(service, _ => _connection.RequestStop()));

        // Assert
        AssertStopped(exitCode);
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Error);
        record.Exception.ShouldBeSameAs(failure);
    }

    [Test]
    public async Task Run_LogsError_WhenHostStopIsCanceledDuringRequestedStop()
    {
        // Arrange
        var service = new ScriptedService { Stop = _ => throw new OperationCanceledException() };

        // Act
        var exitCode = await Run(() => CreateTestHost(service, _ => _connection.RequestStop()));

        // Assert
        AssertStopped(exitCode);
        _logger.Collector.GetSnapshot().ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Error);
    }

    [Test]
    public async Task Run_DisposesHostBeforeReporting_WhenStopIsRequested()
    {
        // Act
        await Run(() => CreateTestHost(new ScriptedService(), _ => _connection.RequestStop()));

        // Assert
        _connection.Calls.ShouldBe([
            nameof(IServiceConnection.Connect),
            Dispose,
            nameof(IServiceConnection.ReportStopped),
        ]);
    }

    [Test]
    public async Task Run_DisposesHostWithoutReportingStopped_WhenHostFails()
    {
        // Act
        await Run(CreateHostThatEndsItself);

        // Assert
        _connection.Calls.ShouldBe([nameof(IServiceConnection.Connect), Dispose]);
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private Task<int> Run(Func<SingleInstanceHost> createHost) =>
        ServiceRunner.Run(_connection, createHost, _logger).WaitAsync(TimeSpan.FromSeconds(30), Token);

    private Exception? AssertFailure(int exitCode, FakeServiceConnection? connection = null)
    {
        var calls = (connection ?? _connection).Calls;
        exitCode.ShouldBe(1);
        calls.ShouldNotContain(nameof(IServiceConnection.ReportStopped));
        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Critical);
        return record.Exception;
    }

    private void AssertStopped(int exitCode)
    {
        exitCode.ShouldBe(0);
        _connection.Calls.ShouldContain(nameof(IServiceConnection.ReportStopped));
        _logger.Collector.GetSnapshot().ShouldNotContain(record => record.Level == LogLevel.Critical);
    }

    private SingleInstanceHost CreateServiceHost() =>
        ServiceStartup.CreateHost([], _folders.Paths, new RedirectionGuardEnabled(), _startup.Files, _connection);

    private SingleInstanceHost CreateHostThatEndsItself() =>
        CreateTestHost(new ScriptedService(), application => application.StopApplication());

    private SingleInstanceHost CreateTestHost(
        IHostedService service,
        Action<IHostApplicationLifetime>? whenStarted = null
    )
    {
        var builder = new HostApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.UseServiceConnection(_connection);
        builder.Services.AddSingleton(Substitute.For<ISessionTracker>());
        builder.Services.AddSingleton(service);
        var host = builder.Build();
        var application = host.Services.GetRequiredService<IHostApplicationLifetime>();
        application.ApplicationStarted.Register(() => whenStarted?.Invoke(application));
        return new SingleInstanceHost(host, CreateLock());
    }

    private SingleInstanceLock CreateLock()
    {
        var handle = Substitute.For<IDisposable>();
        handle.When(file => file.Dispose()).Do(_ => _connection.Calls.Add(Dispose));
        var files = Substitute.For<IFileSystem>();
        files.OpenExclusively(Arg.Any<string>()).Returns(handle);
        return SingleInstanceLock.Acquire(files, _folders.Paths.DataRoot);
    }

    private Task RequestStopAndWait(CancellationToken cancellationToken)
    {
        _connection.RequestStop();
        return Task.Delay(Timeout.Infinite, cancellationToken);
    }

    private sealed class ScriptedService : IHostedService
    {
        public Func<CancellationToken, Task> Start { get; init; } = _ => Task.CompletedTask;

        public Func<CancellationToken, Task> Stop { get; init; } = _ => Task.CompletedTask;

        public Task StartAsync(CancellationToken cancellationToken) => Start(cancellationToken);

        public Task StopAsync(CancellationToken cancellationToken) => Stop(cancellationToken);
    }

    private sealed class ThrowingBackgroundService : BackgroundService
    {
        private readonly Exception _failure;

        public ThrowingBackgroundService(Exception failure) => _failure = failure;

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Yield();
            throw _failure;
        }
    }

    private sealed class ThrowingLogger : ILogger
    {
        public const string Message = "The event log is full.";

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => throw new IOException(Message);
    }
}
