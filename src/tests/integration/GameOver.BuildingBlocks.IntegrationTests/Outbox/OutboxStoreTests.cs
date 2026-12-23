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
    public async Task SaveChanges_StoresNoEvent_WhenFailedAggregateIsNotSavedAgain()
    {
        // Arrange
        var item = await SeedItem();
        await using var scope = CreateScope();
        var tracked = await Find(scope, item.Id);
        tracked.Archive();
        tracked.Rename(new string('x', 101));
        await Should.ThrowAsync<DbUpdateException>(Save(scope));
        Context(scope).Entry(tracked).State = EntityState.Detached;
        Context(scope).Items.Add(TestItem.Create("beta", FamilyId));

        // Act
        await Save(scope);

        // Assert
        Outbox.Deliveries.ShouldBeEmpty();
        var messages = await Messages();
        messages.ShouldBeEmpty();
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
        message.EventName.ShouldBe("test.item-archived");
        message.FamilyId.ShouldBe(FamilyId);
        message.OccurredAt.ShouldBe(Time.GetUtcNow());
        message.FailedAttempts.ShouldBe(1);
    }
}
