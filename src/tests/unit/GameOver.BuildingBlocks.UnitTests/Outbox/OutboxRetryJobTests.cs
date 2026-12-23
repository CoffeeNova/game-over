using GameOver.BuildingBlocks.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.UnitTests.Outbox;

public sealed class OutboxRetryJobTests
{
    [Test]
    public async Task Run_DoesNothing_WhenContextHasNoOutbox()
    {
        // Arrange
        await using var provider = UnreachableOutbox.Services();
        await using var scope = provider.CreateAsyncScope();
        var job = scope
            .ServiceProvider.GetServices<ICleanupJob>()
            .Single(candidate => candidate.Name == $"{UnreachableOutbox.NoOutboxKey}-outbox");

        // Act
        var run = job.Run(TestContext.CurrentContext.CancellationToken);

        // Assert
        await Should.NotThrowAsync(run);
    }
}
