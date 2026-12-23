using GameOver.BuildingBlocks.Infrastructure.Events;
using GameOver.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GameOver.BuildingBlocks.UnitTests.Outbox;

public sealed class OutboxDeliveryTests
{
    [Test]
    public async Task Deliver_ReturnsFailed_WhenDatabaseIsUnavailable()
    {
        // Arrange
        await using var provider = UnreachableOutbox.Services();
        var delivery = provider.GetRequiredService<IOutboxDelivery<UnreachableOutbox.NoteDbContext>>();

        // Act
        var result = await delivery.Deliver(Guid.CreateVersion7(), TestContext.CurrentContext.CancellationToken);

        // Assert
        result.ShouldBe(DeliveryResult.Failed);
        var error = provider
            .GetFakeLogCollector()
            .GetSnapshot()
            .Where(record => record.Level == LogLevel.Error)
            .Where(record => record.Category?.Contains("OutboxDelivery", StringComparison.Ordinal) == true)
            .ShouldHaveSingleItem();
        error.Exception.ShouldBeNull();
        error.Message.ShouldNotContain("private-");
        error.Message.ShouldNotContain("127.0.0.1");
    }
}
