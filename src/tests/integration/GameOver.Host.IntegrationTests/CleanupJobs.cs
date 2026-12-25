using GameOver.BuildingBlocks.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests;

internal static class CleanupJobs
{
    public static async Task<CleanupJobResult> Run(IServiceProvider services, string name)
    {
        await using var scope = services.CreateAsyncScope();
        var job = scope.ServiceProvider.GetServices<ICleanupJob>().SingleOrDefault(job => job.Name == name);
        return await job.ShouldNotBeNull($"The {name} cleanup job must be registered.")
            .Run(TestContext.CurrentContext.CancellationToken);
    }
}
