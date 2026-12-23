using System.Diagnostics;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.BuildingBlocks.Infrastructure.Logging;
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
        logger.LogInformation("Running cleanup {JobName}", name);
        try
        {
            await using var scope = services.CreateAsyncScope();
            var job = scope.ServiceProvider.GetServices<ICleanupJob>().Single(candidate => candidate.Name == name);
            var result = await job.Run(cancellationToken);
            return result switch
            {
                CleanupCompleted => Succeeded,
                CleanupIncompleteError error => ReportIncomplete(name, error, logger),
                null => throw new UnreachableException(),
            };
        }
#pragma warning disable CA1031 // A failed job must not stop the jobs after it; the exit code reports it (ADR-0022, ADR-0031).
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogFailure(logger, name, exception);
            return Failed;
        }
    }

    private static int ReportIncomplete(string name, CleanupIncompleteError error, ILogger logger)
    {
        logger.LogError("Cleanup {JobName} failed for {FailedRows} rows.", name, error.FailedRows);
        return Failed;
    }

    private static void LogFailure(ILogger logger, string name, Exception exception) =>
        logger.LogError(
            "Cleanup {JobName} failed with {ExceptionType}. Stack trace: {ExceptionStackTrace}",
            name,
            exception.TypeName,
            exception.StackFramesWithoutFiles
        );

    private static List<string> JobNames(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        return [.. scope.ServiceProvider.GetServices<ICleanupJob>().Select(job => job.Name)];
    }
}
