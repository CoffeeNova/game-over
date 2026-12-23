namespace GameOver.Windows.Service.Hosting;

// ADR-0030, decision 3.
internal static class ServiceRunner
{
    private const int Stopped = 0;
    private const int Failed = 1;

    // Returns the exit code of the process.
    public static async Task<int> Run(
        IServiceConnection connection,
        Func<SingleInstanceHost> createHost,
        ILogger logger
    )
    {
        var failure = await RunHost(connection, createHost);
        return connection.StopRequested.IsCancellationRequested
            ? await EndAsRequested(connection, failure, logger)
            : EndUnexpectedly(connection, failure, logger);
    }

    private static async Task<Exception?> RunHost(IServiceConnection connection, Func<SingleInstanceHost> createHost)
    {
        try
        {
            await connection.Connect();
            using var instance = createHost();
            await RunUntilStopped(instance.Host, connection);
            return null;
        }
#pragma warning disable CA1031 // The top-level boundary of the process: the caller logs the exception and ends with it (ADR-0030).
        catch (Exception exception)
#pragma warning restore CA1031
        {
            return exception;
        }
    }

    private static async Task RunUntilStopped(IHost host, IServiceConnection connection)
    {
        var started = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStarted;
        try
        {
            await host.RunAsync();
        }
        catch (OperationCanceledException)
            when (connection.StopRequested.IsCancellationRequested && !started.IsCancellationRequested)
        {
            // The stop request canceled the start, so nothing failed.
        }
    }

    private static async Task<int> EndAsRequested(IServiceConnection connection, Exception? failure, ILogger logger)
    {
        try
        {
            if (failure is not null)
                logger.LogError(failure, "GameOver service failed while stopping.");
        }
        finally
        {
            await connection.ReportStopped();
        }

        return Stopped;
    }

    // STOPPED is never reported here: Windows then restarts the service whatever its failure flag says.
    private static int EndUnexpectedly(IServiceConnection connection, Exception? failure, ILogger logger)
    {
        try
        {
            logger.LogCritical(failure, "GameOver service ended unexpectedly.");
        }
        finally
        {
            connection.WaitUntilRunning();
        }

        return Failed;
    }
}
