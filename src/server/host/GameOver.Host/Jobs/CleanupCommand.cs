using System.Diagnostics;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Host.Bootstrap;

namespace GameOver.Host.Jobs;

internal static class CleanupCommand
{
    public const string Name = "cleanup";

    private const int Success = 0;
    private const int JobFailed = 1;

    extension(IServiceProvider services)
    {
        // Returns the exit code of the process.
        public async Task<int> RunCleanupJobs(CancellationToken cancellationToken)
        {
            await services.ValidateStartupOptions(cancellationToken);
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("GameOver.Host.Jobs");
            var exitCode = Success;
            foreach (var name in JobNames(services))
            {
                if (!await TryRun(services, name, logger, cancellationToken))
                    exitCode = JobFailed;
            }

            return exitCode;
        }
    }

    private static async Task<bool> TryRun(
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
            await job.Run(cancellationToken);
            return true;
        }
#pragma warning disable CA1031 // A failed job must not stop the jobs after it; the exit code reports it (ADR-0022, ADR-0031).
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            logger.LogError(
                "Cleanup {JobName} failed with {ExceptionType}. Stack trace: {ExceptionStackTrace}",
                name,
                exception.GetType().FullName,
                new StackTrace(exception, false).ToString()
            );
            return false;
        }
    }

    private static List<string> JobNames(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        return [.. scope.ServiceProvider.GetServices<ICleanupJob>().Select(job => job.Name)];
    }
}
