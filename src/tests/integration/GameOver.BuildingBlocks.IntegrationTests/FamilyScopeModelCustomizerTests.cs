using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.IntegrationTests.TestModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace GameOver.BuildingBlocks.IntegrationTests;

public sealed class FamilyScopeModelCustomizerTests
{
    // The model is built without connecting, so any connection string works.
    private const string UnusedConnectionString = "Host=localhost;Database=unused";

    [Test]
    public async Task Customize_Throws_WhenFamilyOwnedTypeHasNoFamilyOwnedRoot()
    {
        // Arrange
        await using var dataSource = NpgsqlDataSource.Create(UnusedConnectionString);
        var services = new ServiceCollection();
        services.AddFakeLogging();
        services.AddSingleton(dataSource);
        services.AddSingleton<TimeProvider>(new FakeTimeProvider());
        services.AddBuildingBlocksInfrastructure();
        services.AddModuleDbContext<UnscopedHierarchyDbContext>(UnscopedHierarchyDbContext.Schema, "unscoped");
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<UnscopedHierarchyDbContext>();

        // Act
        var act = () => context.Model;

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldContain(nameof(FamilyOwnedLeaf));
    }
}
