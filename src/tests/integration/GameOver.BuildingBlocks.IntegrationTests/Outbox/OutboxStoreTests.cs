using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.BuildingBlocks.Infrastructure.Outbox;
using GameOver.BuildingBlocks.IntegrationTests.TestModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.IntegrationTests.Outbox;

public sealed class OutboxStoreTests : OutboxTestBase
{
    private const string LockKey = "outbox-test";

    [Test]
    public async Task SaveChanges_StoresNeitherChangeNorEvent_WhenSaveFails()
    {
        // Arrange
        var item = await SeedItem();
        await using var scope = CreateScope();
        var stale = await Find(scope, item.Id);
        await Delete(item.Id);
        stale.Archive();

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        var messages = await Messages();
        messages.ShouldBeEmpty();
        Outbox.Deliveries.ShouldBeEmpty();
    }

    [Test]
    public async Task SaveChanges_StoresChangeAndEvent_WhenHandlerFails()
    {
        // Arrange
        var item = await SeedItem();
        Outbox.FailHandler = true;

        // Act
        await Archive(item.Id);

        // Assert
        var isArchived = await IsArchived(item.Id);
        isArchived.ShouldBeTrue();
        await AssertFailedMessage();
    }

    [Test]
    public async Task SaveChanges_StoresChangeAndEvent_WhenLockTransactionIsOpen()
    {
        // Arrange
        var item = await SeedItem();
        Outbox.FailHandler = true;
        await using var scope = CreateScope();
        await Context(scope).AcquireTransactionLock(LockKey, Cancellation);
        var tracked = await Find(scope, item.Id);
        tracked.Archive();

        // Act
        await Save(scope);

        // Assert
        var isArchived = await IsArchived(item.Id);
        isArchived.ShouldBeTrue();
        await AssertFailedMessage();
    }

    [Test]
    public async Task SaveChanges_StoresNeitherChangeNorEvent_WhenSaveFailsInLockTransaction()
    {
        // Arrange
        var item = await SeedItem();
        await using (var scope = CreateScope())
        {
            await Context(scope).AcquireTransactionLock(LockKey, Cancellation);
            var tracked = await Find(scope, item.Id);
            tracked.Archive();
            tracked.Rename(new string('x', 101));

            // Act
            var save = Save(scope);

            // Assert
            await Should.ThrowAsync<DbUpdateException>(save);
        }

        var isArchived = await IsArchived(item.Id);
        isArchived.ShouldBeFalse();
        var messages = await Messages();
        messages.ShouldBeEmpty();
        Outbox.Deliveries.ShouldBeEmpty();
    }

    [Test]
    public async Task Dispose_StoresNoEvent_WhenLockTransactionIsNotCommitted()
    {
        // Arrange
        var item = await SeedItem();

        // Act
        await using (var scope = CreateScope())
        {
            await Context(scope).AcquireTransactionLock(LockKey, Cancellation);
            var tracked = await Find(scope, item.Id);
            tracked.Archive();
            var store = scope.ServiceProvider.GetRequiredService<IOutboxStore<TestDbContext>>();
            store.Add([.. tracked.DomainEvents]).ShouldHaveSingleItem();
            await Context(scope).SaveChangesAsync(Cancellation);
        }

        // Assert
        var isArchived = await IsArchived(item.Id);
        isArchived.ShouldBeFalse();
        var messages = await Messages();
        messages.ShouldBeEmpty();
    }

    [Test]
    public async Task SaveChanges_Throws_WhenContextHasNoOutbox()
    {
        // Arrange
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<NoOutboxDbContext>();
        var item = TestItem.Create("alpha", FamilyId);
        item.Archive();
        context.Add(item);
        var unitOfWork = scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(NoOutboxDbContext.Schema);

        // Act
        var save = unitOfWork.SaveChanges(Cancellation);

        // Assert
        var exception = await Should.ThrowAsync<InvalidOperationException>(save);
        exception.Message.ShouldContain(nameof(NoOutboxDbContext));
        exception.Message.ShouldContain("test.item-archived");
        context.Entry(item).State.ShouldBe(EntityState.Added);
    }

    [Test]
    public async Task Add_ReturnsNoMessage_WhenDomainEventIsNotDeclared()
    {
        // Arrange
        var item = await SeedItem();
        await using var scope = CreateScope();
        var tracked = await Find(scope, item.Id);
        tracked.Rename("renamed");
        var store = scope.ServiceProvider.GetRequiredService<IOutboxStore<TestDbContext>>();

        // Act
        var messageIds = store.Add([.. tracked.DomainEvents]);

        // Assert
        tracked.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<TestItemRenamed>();
        messageIds.ShouldBeEmpty();
    }

    [Test]
    public async Task SaveChanges_StoresEvent_WhenSecondSaveSucceeds()
    {
        // Arrange
        var item = await SeedItem();
        await using var scope = CreateScope();
        var tracked = await Find(scope, item.Id);
        tracked.Archive();
        tracked.Rename(new string('x', 101));
        await Should.ThrowAsync<DbUpdateException>(Save(scope));
        tracked.Rename("valid");

        // Act
        await Save(scope);

        // Assert
        var isArchived = await IsArchived(item.Id);
        isArchived.ShouldBeTrue();
        Outbox.Deliveries.ShouldHaveSingleItem().Event.ShouldBe(new ItemArchived(FamilyId, item.Id));
        var messages = await Messages();
        messages.ShouldBeEmpty();
    }

    [Test]
    public async Task SaveChanges_AddsNoEvent_WhenOneMappingThrows()
    {
        // Arrange
        var first = await SeedItem();
        var second = await SeedItem();
        Outbox.FailRestoredMapping = true;
        await using var scope = CreateScope();
        var archived = await Find(scope, first.Id);
        var restored = await Find(scope, second.Id);
        archived.Archive();
        restored.Restore();

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
        Context(scope).ChangeTracker.Entries<OutboxMessage>().ShouldBeEmpty();
        archived.DomainEvents.ShouldHaveSingleItem();
        restored.DomainEvents.ShouldHaveSingleItem();
        var isArchived = await IsArchived(first.Id);
        isArchived.ShouldBeFalse();
    }

    private async Task Delete(Guid itemId)
    {
        await using var scope = CreateScope();
        var item = await Find(scope, itemId);
        Context(scope).Remove(item);
        await Save(scope);
    }

    private async Task AssertFailedMessage()
    {
        var messages = await Messages();
        var message = messages.ShouldHaveSingleItem();
        message.Type.ShouldBe("test.item-archived");
        message.FamilyId.ShouldBe(FamilyId);
        message.OccurredAt.ShouldBe(Time.GetUtcNow());
        message.FailedAttempts.ShouldBe(1);
    }
}
