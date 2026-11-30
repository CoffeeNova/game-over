using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.IntegrationTests.TestModel;
using GameOver.BuildingBlocks.IntegrationTests.TestModel.Specifications;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.IntegrationTests;

public sealed class RepositoryTests : PersistenceTestBase
{
    [Test]
    public async Task Add_Persists_WhenUnitOfWorkSaves()
    {
        // Arrange
        var item = TestItem.Create("alpha", FamilyId);

        // Act
        await Seed(item);

        // Assert
        await using var scope = CreateScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IRepository<TestItem>>().GetById(item.Id, default);
        loaded.ShouldNotBeNull().Name.ShouldBe("alpha");
    }

    [Test]
    public async Task List_ReturnsMatchingItems_WhenSpecificationFilters()
    {
        // Arrange
        await Seed(
            TestItem.Create("alpha", FamilyId),
            TestItem.Create("alpine", FamilyId),
            TestItem.Create("beta", FamilyId)
        );
        await using var scope = CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<TestItem>>();

        // Act
        var items = await repository.List(new TestItemsByNamePrefixSpec("alp"), default);

        // Assert
        items.Select(e => e.Name).ShouldBe(["alpha", "alpine"], ignoreOrder: true);
    }

    [Test]
    public async Task List_ProjectsToModel_WhenProjectionSpecification()
    {
        // Arrange
        var item = TestItem.Create("alpha", FamilyId);
        await Seed(item);
        await using var scope = CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<TestItem>>();

        // Act
        var models = await repository.List(new TestItemModelsSpec(), default);

        // Assert
        models.ShouldBe([new TestItemModel(item.Id, "alpha")]);
    }

    [Test]
    public async Task List_DoesNotTrack_WhenReadRepository()
    {
        // Arrange
        await Seed(TestItem.Create("alpha", FamilyId));
        await using var scope = CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<TestItem>>();

        // Act
        await repository.List(new AllTestItemsSpec(), default);

        // Assert
        scope.ServiceProvider.GetRequiredService<TestDbContext>().ChangeTracker.Entries().ShouldBeEmpty();
    }

    [Test]
    public async Task AnyAndCount_ReturnExpected_WhenItemsExist()
    {
        // Arrange
        await Seed(TestItem.Create("alpha", FamilyId), TestItem.Create("beta", FamilyId));
        await using var scope = CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<TestItem>>();

        // Act
        var any = await repository.Any(new TestItemsByNamePrefixSpec("be"), default);
        var count = await repository.Count(new AllTestItemsSpec(), default);

        // Assert
        any.ShouldBeTrue();
        count.ShouldBe(2);
    }

    [Test]
    public async Task List_AppliesQueryFilter_WhenSpecificationIgnoresQueryFilters()
    {
        // Arrange
        var otherFamilyId = Guid.CreateVersion7();
        await Seed(TestItem.Create("own", FamilyId));
        await using (var otherScope = CreateScope(otherFamilyId))
        {
            otherScope
                .ServiceProvider.GetRequiredService<IRepository<TestItem>>()
                .Add(TestItem.Create("foreign", otherFamilyId));
            await otherScope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(ModuleKey).SaveChanges(default);
        }
        await using var scope = CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<TestItem>>();

        // Act
        var items = await repository.List(new AllTestItemsIgnoringFiltersSpec(), default);

        // Assert
        items.ShouldHaveSingleItem().Name.ShouldBe("own");
    }
}
