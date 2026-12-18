namespace GameOver.Windows.Service.Hosting;

// Replaces the console lifetime status messages, which log the content root path.
internal sealed class ServiceLifecycleLogger : IHostedService
{
    private readonly ILogger<ServiceLifecycleLogger> _logger;
    private readonly ServiceRunMode _runMode;

    public ServiceLifecycleLogger(ILogger<ServiceLifecycleLogger> logger, ServiceRunMode runMode)
    {
        _logger = logger;
        _runMode = runMode;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("GameOver service started in {RunMode} mode.", _runMode);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("GameOver service stopping.");
        return Task.CompletedTask;
    }
}
