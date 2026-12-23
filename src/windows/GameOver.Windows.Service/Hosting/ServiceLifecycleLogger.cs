namespace GameOver.Windows.Service.Hosting;

// Replaces the console lifetime status messages, which log the content root path.
internal sealed class ServiceLifecycleLogger : IHostedLifecycleService
{
    private readonly ILogger<ServiceLifecycleLogger> _logger;
    private readonly ServiceRunMode _runMode;

    public ServiceLifecycleLogger(ILogger<ServiceLifecycleLogger> logger, ServiceRunMode runMode)
    {
        _logger = logger;
        _runMode = runMode;
    }

    public Task StartingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("GameOver service started in {RunMode} mode.", _runMode);
        if (_runMode == ServiceRunMode.Console)
            _logger.LogInformation("Agents are not started in console mode.");

        return Task.CompletedTask;
    }

    public Task StoppingAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("GameOver service stopping.");
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
