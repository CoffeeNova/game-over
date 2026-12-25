using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Infrastructure.Events;
using GameOver.BuildingBlocks.Infrastructure.Outbox;
using GameOver.BuildingBlocks.IntegrationTests.TestModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace GameOver.BuildingBlocks.IntegrationTests.Outbox;

public sealed class OutboxDeliveryTests : OutboxTestBase
{
    [Test]
    public async Task SaveChanges_DeliversEventAndDeletesRow_WhenHandlerSucceeds()
    {
        // Arrange
        var item = await SeedItem();

        // Act
        await Archive(item.Id);

        // Assert
        var delivery = Outbox.Deliveries.ShouldHaveSingleItem();
        delivery.Event.ShouldBe(new ItemArchived(FamilyId, item.Id));
        delivery.VisibleItems[item.Id].ShouldBeTrue();
        var messages = await Messages();
        messages.ShouldBeEmpty();
    }

    [Test]
    public async Task SaveChanges_DeletesRow_WhenNoHandlerIsRegistered()
    {
        // Arrange
        var item = await SeedItem();
        await using var scope = CreateScope();
        var tracked = await Find(scope, item.Id);
        tracked.Restore();

        // Act
        await Save(scope);

        // Assert
        var messages = await Messages();
        messages.ShouldBeEmpty();
        ErrorsOfDelivery().ShouldBeEmpty();
    }

    [Test]
    public async Task SaveChanges_DeliversEvent_WhenRequestIsCancelledAfterCommit()
    {
        // Arrange
        var item = await SeedItem();
        Probe.CancelAfterFirst = true;
        await using var scope = CreateScope();
        var tracked = await Find(scope, item.Id);
        tracked.Archive();
        Context(scope).Items.Add(TestItem.Create("beta", FamilyId));
        var unitOfWork = scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(ModuleKey);

        // Act
        await unitOfWork.SaveChanges(Probe.Cancellation.Token);

        // Assert
        Probe.Cancellation.IsCancellationRequested.ShouldBeTrue();
        Outbox.Deliveries.ShouldHaveSingleItem().Event.ItemId.ShouldBe(item.Id);
        var messages = await Messages();
        messages.ShouldBeEmpty();
    }

    [Test]
    public async Task SaveChanges_LimitsHandlerToFamilyOfEvent_WhenCallerHasTwoFamilies()
    {
        // Arrange
        var otherFamilyId = Guid.CreateVersion7();
        var item = await SeedItem();
        await SeedItem(otherFamilyId);

        // Act
        await Archive(item.Id, FamilyId, otherFamilyId);

        // Assert
        var delivery = Outbox.Deliveries.ShouldHaveSingleItem();
        delivery.Caller.ShouldBeOfType<SystemCaller>();
        delivery.FamilyIds.ShouldBe([FamilyId]);
        delivery.VisibleItems.Keys.ShouldBe([item.Id]);
    }

    [Test]
    public async Task Deliver_IncrementsFailedAttempts_WhenHandlerFailsAgain()
    {
        // Arrange
        var messageId = await StoreFailedEvent();
        Outbox.FailHandler = true;

        // Act
        var result = await Deliver(messageId);

        // Assert
        result.ShouldBe(DeliveryResult.Failed);
        var messages = await Messages();
        messages.ShouldHaveSingleItem().FailedAttempts.ShouldBe(2);
        var error = ErrorsOfDelivery()[^1];
        error.ShouldContain(messageId.ToString());
        error.ShouldContain("test.item-archived");
        error.ShouldContain("Failed attempts: 2.");
    }

    [Test]
    public async Task Deliver_DeletesRow_WhenHandlerWorksAgain()
    {
        // Arrange
        var messageId = await StoreFailedEvent();

        // Act
        var result = await Deliver(messageId);

        // Assert
        result.ShouldBe(DeliveryResult.Delivered);
        Outbox.Deliveries.ShouldHaveSingleItem();
        var messages = await Messages();
        messages.ShouldBeEmpty();
    }

    [Test]
    public async Task Deliver_IncrementsFailedAttempts_WhenRowCannotBeDeleted()
    {
        // Arrange
        var messageId = await StoreFailedEvent();
        await RefuseRowDeletion();

        // Act
        var result = await Deliver(messageId);

        // Assert
        result.ShouldBe(DeliveryResult.Failed);
        Outbox.Deliveries.ShouldHaveSingleItem();
        var messages = await Messages();
        messages.ShouldHaveSingleItem().FailedAttempts.ShouldBe(2);
        ErrorsOfDelivery()[^1].ShouldContain("Failed attempts: 2.");
    }

    [Test]
    public async Task Deliver_ReturnsDelivered_WhenMessageIsGone()
    {
        // Act
        var result = await Deliver(Guid.CreateVersion7());

        // Assert
        result.ShouldBe(DeliveryResult.Delivered);
        Outbox.Deliveries.ShouldBeEmpty();
    }

    [Test]
    public async Task Deliver_ThrowsAndCountsNoAttempt_WhenCancelledDuringHandler()
    {
        // Arrange
        var messageId = await StoreFailedEvent();
        var errorsBefore = ErrorsOfDelivery().Count;
        using var cancellation = new CancellationTokenSource();
        Outbox.CancelDuringHandler = cancellation;
        var delivery = Services.GetRequiredService<IOutboxDelivery<TestDbContext>>();

        // Act
        var deliver = delivery.Deliver(messageId, cancellation.Token);

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(deliver);
        var messages = await Messages();
        messages.ShouldHaveSingleItem().FailedAttempts.ShouldBe(1);
        ErrorsOfDelivery().Count.ShouldBe(errorsBefore);
    }

    [TearDown]
    public Task AllowRowDeletion() => Execute("DROP TRIGGER IF EXISTS refuse_deletion ON test.outbox_messages");

    private static Task RefuseRowDeletion() =>
        Execute(
            """
            CREATE OR REPLACE FUNCTION test.refuse_deletion() RETURNS trigger LANGUAGE plpgsql
                AS $$ BEGIN RAISE EXCEPTION 'Deletion refused by the test.'; END $$;
            CREATE TRIGGER refuse_deletion BEFORE DELETE ON test.outbox_messages
                FOR EACH ROW EXECUTE FUNCTION test.refuse_deletion();
            """
        );

    private static async Task Execute(string sql)
    {
        await using var dataSource = NpgsqlDataSource.Create(PostgresFixture.ConnectionString);
        await using var command = dataSource.CreateCommand(sql);
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    private List<string> ErrorsOfDelivery() =>
        [
            .. Services
                .GetFakeLogCollector()
                .GetSnapshot()
                .Where(record => record.Level == LogLevel.Error)
                .Where(record => record.Category?.Contains("OutboxDelivery", StringComparison.Ordinal) == true)
                .Select(record => $"{record.Message} {record.Exception}"),
        ];
}
