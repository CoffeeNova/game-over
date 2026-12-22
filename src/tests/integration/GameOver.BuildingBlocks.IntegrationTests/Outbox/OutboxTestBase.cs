using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Events;
using GameOver.BuildingBlocks.Infrastructure.Outbox;
using GameOver.BuildingBlocks.IntegrationTests.TestModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.IntegrationTests.Outbox;

public abstract class OutboxTestBase : DataTestBase
{
    protected OutboxProbe Outbox { get; private set; } = new();

    protected static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    protected override void ConfigureServices(IServiceCollection services)
    {
        Outbox = new OutboxProbe();
        services
            .AddSingleton(Outbox)
            .AddIntegrationEvent<TestItemArchived, ItemArchived>("test.item-archived", archived => new ItemArchived(
                archived.FamilyId,
                archived.Id
            ))
            .AddIntegrationEvent<TestItemRestored, ItemRestored>("test.item-restored", MapRestored)
            .AddIntegrationEventHandler<ItemArchived, RecordingItemArchivedHandler>()
            .AddModuleDbContext<NoOutboxDbContext>(NoOutboxDbContext.Schema, NoOutboxDbContext.Schema);
    }

    protected async Task<TestItem> SeedItem(Guid? familyId = null)
    {
        var item = TestItem.Create("alpha", familyId ?? FamilyId);
        await Seed(Cancellation, item);
        return item;
    }

    protected async Task Archive(Guid itemId, params Guid[] familyIds)
    {
        await using var scope = CreateScope(familyIds);
        var item = await Find(scope, itemId);
        item.Archive();
        await Save(scope);
    }

    protected async Task<Guid> StoreFailedEvent()
    {
        await ArchiveWithFailingHandler();
        var messages = await Messages();
        return messages.ShouldHaveSingleItem().Id;
    }

    protected async Task ArchiveWithFailingHandler()
    {
        var item = await SeedItem();
        Outbox.FailHandler = true;
        await Archive(item.Id);
        Outbox.FailHandler = false;
    }

    protected Task<DeliveryResult> Deliver(Guid messageId) =>
        Services.GetRequiredService<IOutboxDelivery<TestDbContext>>().Deliver(messageId, Cancellation);

    protected async Task<bool> IsArchived(Guid itemId)
    {
        await using var scope = CreateScope();
        var item = await Find(scope, itemId);
        return item.IsArchived;
    }

    private protected async Task<IReadOnlyList<OutboxMessage>> Messages()
    {
        await using var scope = CreateAnonymousScope();
        return await Context(scope).Set<OutboxMessage>().AsNoTracking().ToListAsync(Cancellation);
    }

    protected static Task<TestItem> Find(AsyncServiceScope scope, Guid itemId) =>
        Context(scope)
            .Items.IgnoreQueryFilters([TestDbContext.NotArchivedFilter])
            .SingleAsync(item => item.Id == itemId, Cancellation);

    protected static Task Save(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(ModuleKey).SaveChanges(Cancellation);

    protected static TestDbContext Context(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<TestDbContext>();

    private ItemRestored MapRestored(TestItemRestored restored) =>
        Outbox.FailRestoredMapping
            ? throw new InvalidOperationException("Mapping failure requested by the test.")
            : new ItemRestored(restored.FamilyId, restored.Id);
}
