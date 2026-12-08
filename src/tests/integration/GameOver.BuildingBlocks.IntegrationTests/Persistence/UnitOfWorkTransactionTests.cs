using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.IntegrationTests.TestModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.IntegrationTests.Persistence;

public sealed class UnitOfWorkTransactionTests : PersistenceTestBase
{
    [Test]
    public async Task SaveChanges_CommitsOpenTransaction_WhenOneWasBegun()
    {
        // Arrange
        var item = TestItem.Create("alpha", FamilyId);

        // Act
        await SaveInsideTransaction(item);

        // Assert
        var exists = await Exists(item.Id);
        exists.ShouldBeTrue();
    }

    [Test]
    public async Task SaveChanges_DispatchesEventsAfterCommit_WhenTransactionWasBegun()
    {
        // Arrange
        var item = TestItem.Create("alpha", FamilyId);

        // Act
        await SaveInsideTransaction(item);

        // Assert
        Probe.Received.ShouldBe([(item.Id, true)]);
    }

    [Test]
    public async Task Dispose_RollsBack_WhenSaveChangesWasNotCalled()
    {
        // Arrange
        var item = TestItem.Create("alpha", FamilyId);

        // Act
        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            await context.Database.BeginTransactionAsync();
            context.Items.Add(item);
            await context.SaveChangesAsync();
        }

        // Assert
        var exists = await Exists(item.Id);
        exists.ShouldBeFalse();
    }

    private async Task SaveInsideTransaction(TestItem item)
    {
        await using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<TestDbContext>().Database.BeginTransactionAsync();
        scope.ServiceProvider.GetRequiredService<IRepository<TestItem>>().Add(item);
        await scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(ModuleKey).SaveChanges(default);
    }

    private async Task<bool> Exists(Guid id)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        return await context.Items.AnyAsync(item => item.Id == id);
    }
}
