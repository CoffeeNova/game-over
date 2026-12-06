using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.IntegrationTests.TestModel;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.IntegrationTests;

public sealed class UnitOfWorkTests : PersistenceTestBase
{
    [Test]
    public async Task SaveChanges_SetsAuditTimestamps_WhenAddedAndModified()
    {
        // Arrange
        var createdAt = Time.GetUtcNow();
        var item = TestItem.Create("alpha", FamilyId);
        await Seed(item);
        Time.Advance(TimeSpan.FromMinutes(5));

        // Act
        await using (var scope = CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IRepository<TestItem>>();
            var tracked = await repository.GetById(item.Id, default);
            tracked.ShouldNotBeNull().Rename("renamed");
            await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(ModuleKey).SaveChanges(default);
        }

        // Assert
        await using var assertScope = CreateScope();
        var loaded = await assertScope
            .ServiceProvider.GetRequiredService<IReadRepository<TestItem>>()
            .GetById(item.Id, default);
        loaded.ShouldNotBeNull();
        loaded.CreatedAt.ShouldBe(createdAt);
        loaded.UpdatedAt.ShouldBe(createdAt.AddMinutes(5));
    }

    [Test]
    public async Task SaveChanges_PublishesDomainEvent_AfterCommit()
    {
        // Arrange
        var item = TestItem.Create("alpha", FamilyId);

        // Act
        await Seed(item);

        // Assert
        Probe.Received.ShouldBe([(item.Id, true)]);
        item.DomainEvents.ShouldBeEmpty();
    }

    [Test]
    public async Task SaveChanges_Commits_WhenDomainEventHandlerThrows()
    {
        // Arrange
        Probe.ThrowOnHandle = true;
        var item = TestItem.Create("alpha", FamilyId);

        // Act
        await Seed(item);

        // Assert
        await using var scope = CreateScope();
        var loaded = await scope
            .ServiceProvider.GetRequiredService<IReadRepository<TestItem>>()
            .GetById(item.Id, default);
        loaded.ShouldNotBeNull();
    }

    [Test]
    public async Task SaveChanges_Commits_WhenDomainEventHandlerCannotBeCreated()
    {
        // Arrange
        Probe.FailHandlerCreation = true;
        var item = TestItem.Create("alpha", FamilyId);

        // Act
        await Seed(item);

        // Assert
        await using var scope = CreateScope();
        var loaded = await scope
            .ServiceProvider.GetRequiredService<IReadRepository<TestItem>>()
            .GetById(item.Id, default);
        loaded.ShouldNotBeNull();
    }

    [Test]
    public async Task SaveChanges_DispatchesAllDomainEvents_WhenRequestIsCancelledAfterCommit()
    {
        // Arrange
        Probe.CancelAfterFirst = true;
        var first = TestItem.Create("alpha", FamilyId);
        var second = TestItem.Create("beta", FamilyId);

        // Act
        await Seed(Probe.Cancellation.Token, first, second);

        // Assert
        Probe.Received.Select(received => received.Id).ShouldBe([first.Id, second.Id], ignoreOrder: true);
    }

    [Test]
    public async Task SaveChanges_Commits_WhenDomainEventHasNoHandler()
    {
        // Arrange
        var item = TestItem.Create("alpha", FamilyId);
        await Seed(item);

        // Act
        await using (var scope = CreateScope())
        {
            var tracked = await scope
                .ServiceProvider.GetRequiredService<IRepository<TestItem>>()
                .GetById(item.Id, default);
            tracked.ShouldNotBeNull().Rename("renamed");
            await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(ModuleKey).SaveChanges(default);
        }

        // Assert
        await using var assertScope = CreateScope();
        var loaded = await assertScope
            .ServiceProvider.GetRequiredService<IReadRepository<TestItem>>()
            .GetById(item.Id, default);
        loaded.ShouldNotBeNull().Name.ShouldBe("renamed");
    }
}
