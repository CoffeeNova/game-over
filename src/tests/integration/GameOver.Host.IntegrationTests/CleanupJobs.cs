using GameOver.BuildingBlocks.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests;

internal static class CleanupJobs
{
    // Runs one registered job in a scope of its own, as the cleanup command does.
    public static async Task Run(IServiceProvider services, string name)
    {
        await using var scope = services.CreateAsyncScope();
        var job = scope.ServiceProvider.GetServices<ICleanupJob>().SingleOrDefault(job => job.Name == name);
        await job.ShouldNotBeNull($"The {name} cleanup job must be registered.")
            .Run(TestContext.CurrentContext.CancellationToken);
    }
}
