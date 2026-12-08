using GameOver.BuildingBlocks.Infrastructure.Jobs;
using Microsoft.Extensions.Options;

namespace GameOver.Host.Jobs;

/// <summary>
/// The <c>cleanup</c> command: runs every module's cleanup job once and exits. Scheduled work runs as a container
/// job on a cron, never inside the API process. A failing job fails the process, so the scheduler reports it.
/// </summary>
internal static class CleanupCommand
{
    public const string Name = "cleanup";

    extension(IServiceProvider services)
    {
        public async Task RunCleanupJobs(CancellationToken cancellationToken)
        {
            // The web host is never started here, so options marked ValidateOnStart are validated explicitly.
            var validator = services.GetService<IAsyncStartupValidator>();
            if (validator is not null)
                await validator.ValidateAsync(cancellationToken);

            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("GameOver.Host.Jobs");
            foreach (var name in JobNames(services))
            {
                // Each job gets its own scope and DbContext, so one job's failure leaves no state behind for the next.
                await using var scope = services.CreateAsyncScope();
                var job = scope.ServiceProvider.GetServices<ICleanupJob>().Single(candidate => candidate.Name == name);
                logger.LogInformation("Running cleanup {JobName}", name);
                await job.Run(cancellationToken);
            }
        }
    }

    private static List<string> JobNames(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        return [.. scope.ServiceProvider.GetServices<ICleanupJob>().Select(job => job.Name)];
    }
}
