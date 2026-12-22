using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.IntegrationTests.Outbox;

public sealed class OutboxRetryJobTests : OutboxTestBase
{
    private const string UnknownEvent = "test.unknown";

    [Test]
    public async Task Run_DeliversEvent_WhenItIsFiveMinutesOld()
    {
        // Arrange
        await StoreFailedEvent();
        Time.Advance(TimeSpan.FromMinutes(5));

        // Act
        await Run("test-outbox");

        // Assert
        Outbox.Deliveries.ShouldHaveSingleItem();
        var messages = await Messages();
        messages.ShouldBeEmpty();
    }

    [Test]
    public async Task Run_SkipsEvent_WhenItIsYounger()
    {
        // Arrange
        await StoreFailedEvent();
        Time.Advance(new TimeSpan(0, 4, 59));

        // Act
        await Run("test-outbox");

        // Assert
        Outbox.Deliveries.ShouldBeEmpty();
        var messages = await Messages();
        messages.ShouldHaveSingleItem().FailedAttempts.ShouldBe(1);
    }

    [Test]
    public async Task Run_DeliversOtherEventsAndThrows_WhenOneFails()
    {
        // Arrange
        await StoreUnknownEvent();
        Time.Advance(TimeSpan.FromMinutes(1));
        await ArchiveWithFailingHandler();
        Time.Advance(TimeSpan.FromMinutes(10));

        // Act
        var run = Run("test-outbox");

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(run);
        Outbox.Deliveries.ShouldHaveSingleItem();
        var messages = await Messages();
        var left = messages.ShouldHaveSingleItem();
        left.Type.ShouldBe(UnknownEvent);
        left.FailedAttempts.ShouldBe(1);
    }

    [Test]
    public async Task Run_DoesNothing_WhenContextHasNoOutbox()
    {
        // Act
        var run = Run("no_outbox-outbox");

        // Assert
        await Should.NotThrowAsync(run);
    }

    private async Task Run(string name)
    {
        await using var scope = Services.CreateAsyncScope();
        var job = scope.ServiceProvider.GetServices<ICleanupJob>().Single(candidate => candidate.Name == name);
        await job.Run(Cancellation);
    }

    private async Task StoreUnknownEvent()
    {
        await using var scope = CreateAnonymousScope();
        Context(scope).Add(OutboxMessage.Create(UnknownEvent, FamilyId, "{}", Time.GetUtcNow()));
        await Context(scope).SaveChangesAsync(Cancellation);
    }
}
