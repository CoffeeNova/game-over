using System.Diagnostics;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Host.Bootstrap;

namespace GameOver.Host.Jobs;

internal static class CleanupCommand
{
    public const string Name = "cleanup";
    private const int Succeeded = 0;
    private const int Failed = 1;

    extension(IServiceProvider services)
    {
        // Returns the exit code of the process.
        public async Task<int> RunCleanupJobs(CancellationToken cancellationToken)
        {
            await services.ValidateStartupOptions(cancellationToken);
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("GameOver.Host.Jobs");
            var exitCode = Succeeded;
            foreach (var name in JobNames(services))
            {
                if (await RunJob(services, name, logger, cancellationToken) == Failed)
                    exitCode = Failed;
            }

            return exitCode;
        }
    }

    private static async Task<int> RunJob(
        IServiceProvider services,
        string name,
        ILogger logger,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await using var scope = services.CreateAsyncScope();
            var job = scope.ServiceProvider.GetServices<ICleanupJob>().Single(candidate => candidate.Name == name);
            logger.LogInformation("Running cleanup {JobName}", name);
            var result = await job.Run(cancellationToken);
            return result switch
            {
                CleanupCompleted => Succeeded,
                CleanupIncompleteError error => ReportIncomplete(name, error, logger),
                null => throw new UnreachableException(),
            };
        }
#pragma warning disable CA1031 // One job must not stop the others; it is logged and the command exits as failed (ADR-0022).
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            logger.LogError(exception, "Cleanup {JobName} failed.", name);
            return Failed;
        }
    }

    private static int ReportIncomplete(string name, CleanupIncompleteError error, ILogger logger)
    {
        logger.LogError("Cleanup {JobName} failed for {FailedRows} rows.", name, error.FailedRows);
        return Failed;
    }

    private static List<string> JobNames(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        return [.. scope.ServiceProvider.GetServices<ICleanupJob>().Select(job => job.Name)];
    }
}
