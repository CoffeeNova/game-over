using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Host.Bootstrap;

namespace GameOver.Host.Jobs;

internal static class CleanupCommand
{
    public const string Name = "cleanup";

    extension(IServiceProvider services)
    {
        public async Task RunCleanupJobs(CancellationToken cancellationToken)
        {
            await services.ValidateStartupOptions(cancellationToken);
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("GameOver.Host.Jobs");
            foreach (var name in JobNames(services))
            {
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
