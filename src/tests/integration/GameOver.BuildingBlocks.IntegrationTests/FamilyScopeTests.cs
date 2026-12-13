using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Persistence;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using GameOver.BuildingBlocks.IntegrationTests.TestModel;
using GameOver.BuildingBlocks.IntegrationTests.TestModel.Specifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.IntegrationTests;

public sealed class FamilyScopeTests : PersistenceTestBase
{
    private readonly Guid _otherFamilyId = Guid.CreateVersion7();

    [Test]
    public async Task FamilyScope_ReturnsNothing_WhenCallerIsAnonymous()
    {
        // Arrange
        await SeedBothFamilies();
        await using var scope = CreateAnonymousScope();

        // Act
        var names = await ReadNames(scope);

        // Assert
        names.ShouldBeEmpty();
    }

    [Test]
    public async Task FamilyScope_ReturnsOnlyOwnFamily_WhenCallerHasOneFamily()
    {
        // Arrange
        await SeedBothFamilies();
        await using var scope = CreateScope(FamilyId);

        // Act
        var names = await ReadNames(scope);

        // Assert
        names.ShouldBe(["a"]);
    }

    [Test]
    public async Task FamilyScope_ReturnsBothFamilies_WhenCallerHasTwoFamilies()
    {
        // Arrange
        await SeedBothFamilies();
        await using var scope = CreateScope(FamilyId, _otherFamilyId);

        // Act
        var names = await ReadNames(scope);

        // Assert
        names.ShouldBe(["a", "b"], ignoreOrder: true);
    }

    [Test]
    public async Task FamilyScope_KeepsFamiliesPerScope_WhenScopesRunInParallel()
    {
        // Arrange
        await SeedBothFamilies();
        await using var scopeA = CreateScope(FamilyId);
        await using var scopeB = CreateScope(_otherFamilyId);

        // Act
        var results = await Task.WhenAll(ReadNames(scopeA), ReadNames(scopeB));

        // Assert
        results[0].ShouldBe(["a"]);
        results[1].ShouldBe(["b"]);
    }

    [Test]
    public async Task FamilyScope_UsesFamiliesSetAfterContextCreation_WhenContextIsSetLate()
    {
        // Arrange
        await SeedBothFamilies();
        await using var scope = CreateAnonymousScope();
        var before = await ReadNames(scope);

        // Act
        scope
            .ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(new ParentCaller(Guid.NewGuid()), [FamilyId]);
        var after = await ReadNames(scope);

        // Assert
        before.ShouldBeEmpty();
        after.ShouldBe(["a"]);
    }

    [Test]
    public async Task AcrossFamilies_ReturnsAllFamilies_WhenCallerIsAnonymous()
    {
        // Arrange
        await SeedBothFamilies();
        await using var scope = CreateAnonymousScope();
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();

        // Act
        var names = await context.Items.AcrossFamilies().Select(item => item.Name).ToListAsync();

        // Assert
        names.ShouldBe(["a", "b"], ignoreOrder: true);
    }

    [Test]
    public async Task AcrossFamilies_KeepsOtherFilters_WhenCallerIsAnonymous()
    {
        // Arrange
        var archived = TestItem.Create("archived", _otherFamilyId);
        archived.Archive();
        await Seed(TestItem.Create("a", FamilyId), TestItem.Create("b", _otherFamilyId), archived);
        await using var scope = CreateAnonymousScope();
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();

        // Act
        var names = await context.Items.AcrossFamilies().Select(item => item.Name).ToListAsync();

        // Assert
        names.ShouldBe(["a", "b"], ignoreOrder: true);
    }

    [Test]
    public async Task FamilyScope_AppliesToRepository_WhenSpecificationIsEvaluated()
    {
        // Arrange
        await SeedBothFamilies();
        await using var scope = CreateScope(FamilyId);
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<TestItem>>();

        // Act
        var items = await repository.List(new AllTestItemsSpec(), CancellationToken.None);

        // Assert
        items.Select(item => item.Name).ShouldBe(["a"]);
    }

    private static async Task<List<string>> ReadNames(AsyncServiceScope scope)
    {
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        return await context.Items.Select(item => item.Name).ToListAsync();
    }

    private Task SeedBothFamilies() => Seed(TestItem.Create("a", FamilyId), TestItem.Create("b", _otherFamilyId));
}
