using GameOver.BuildingBlocks.Domain;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.BuildingBlocks.IntegrationTests.TestModel;
using Microsoft.EntityFrameworkCore.Metadata;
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

    [Test]
    public async Task Customize_Throws_WhenFamilyOwnedRootDoesNotMapFamilyId()
    {
        // Arrange
        await using var dataSource = NpgsqlDataSource.Create(UnusedConnectionString);
        var services = new ServiceCollection();
        services.AddFakeLogging();
        services.AddSingleton(dataSource);
        services.AddSingleton<TimeProvider>(new FakeTimeProvider());
        services.AddBuildingBlocksInfrastructure();
        services.AddModuleDbContext<UnmappedFamilyIdDbContext>(UnmappedFamilyIdDbContext.Schema, "unmapped");
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<UnmappedFamilyIdDbContext>();

        // Act
        var act = () => context.Model;

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldContain("is not mapped");
    }

    // The database compares the original FamilyId on UPDATE and DELETE; derived and owned types are covered by their root.
    [Test]
    public async Task Customize_MarksFamilyIdAsConcurrencyToken_WhenEntityIsFamilyOwnedRoot()
    {
        // Arrange
        await using var dataSource = NpgsqlDataSource.Create(UnusedConnectionString);
        var services = new ServiceCollection();
        services.AddFakeLogging();
        services.AddSingleton(dataSource);
        services.AddSingleton<TimeProvider>(new FakeTimeProvider());
        services.AddBuildingBlocksInfrastructure();
        services.AddModuleDbContext<TestDbContext>(TestDbContext.Schema, "model");
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();

        // Act
        var roots = context
            .Model.GetEntityTypes()
            .Where(entityType => IsFamilyOwnedRoot(entityType))
            .ToDictionary(entityType => entityType.ClrType, entityType => entityType);

        // Assert
        roots.Keys.ShouldBe([typeof(TestItem), typeof(TestGroup)], ignoreOrder: true);
        foreach (var root in roots.Values)
            root.FindProperty(nameof(IFamilyOwned.FamilyId))!.IsConcurrencyToken.ShouldBeTrue();
    }

    // The database compares the stored owner of an owned entity that has its own key: the foreign key is in the WHERE
    // clause of UPDATE and DELETE. A foreign key that is part of the key, or that lives in the root row, needs no token.
    [Test]
    public async Task Customize_MarksOwnershipForeignKeyAsConcurrencyToken_WhenOwnedEntityHasOwnTableAndOwnKey()
    {
        // Arrange
        await using var dataSource = NpgsqlDataSource.Create(UnusedConnectionString);
        var services = new ServiceCollection();
        services.AddFakeLogging();
        services.AddSingleton(dataSource);
        services.AddSingleton<TimeProvider>(new FakeTimeProvider());
        services.AddBuildingBlocksInfrastructure();
        services.AddModuleDbContext<OwnedLinesDbContext>(OwnedLinesDbContext.Schema, "owned_model");
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<OwnedLinesDbContext>();

        // Act
        var tokens = context
            .Model.GetEntityTypes()
            .Where(entityType => entityType.IsOwned())
            .ToDictionary(
                entityType => entityType.ClrType,
                entityType => entityType.FindOwnership()!.Properties.Any(property => property.IsConcurrencyToken)
            );

        // Assert
        tokens.ShouldBe(
            new Dictionary<Type, bool>
            {
                [typeof(OwnedLine)] = true,
                [typeof(OwnedNote)] = true,
                [typeof(OwnedDetail)] = false,
                [typeof(OwnedSettings)] = false,
            },
            ignoreOrder: true
        );
    }

    [Test]
    public async Task Customize_Throws_WhenFamilyOwnedHierarchyUsesTablePerTypeStrategy()
    {
        // Arrange
        await using var provider = BuildProvider<TablePerTypeStrategyDbContext>(TablePerTypeStrategyDbContext.Schema);
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TablePerTypeStrategyDbContext>();

        // Act
        var act = () => context.Model;

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldContain(nameof(InheritanceDerived));
    }

    [Test]
    public async Task Customize_Throws_WhenFamilyOwnedDerivedTypeHasItsOwnTable()
    {
        // Arrange
        await using var provider = BuildProvider<TablePerTypeTablesDbContext>(TablePerTypeTablesDbContext.Schema);
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TablePerTypeTablesDbContext>();

        // Act
        var act = () => context.Model;

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldContain(nameof(InheritanceDerived));
    }

    [Test]
    public async Task Customize_Throws_WhenNestedOwnedEntityUsesAlternateOwnershipKey()
    {
        // Arrange
        await using var provider = BuildProvider<NestedAlternateKeyDbContext>(NestedAlternateKeyDbContext.Schema);
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<NestedAlternateKeyDbContext>();

        // Act
        var act = () => context.Model;

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldContain(nameof(AlternateKeyNote));
    }

    [Test]
    public async Task Customize_BuildsModel_WhenFamilyOwnedHierarchyUsesTablePerHierarchy()
    {
        // Arrange
        await using var provider = BuildProvider<TablePerHierarchyDbContext>(TablePerHierarchyDbContext.Schema);
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TablePerHierarchyDbContext>();

        // Act
        var model = context.Model;

        // Assert
        model.FindEntityType(typeof(InheritanceDerived)).ShouldNotBeNull();
    }

    [Test]
    public async Task Customize_BuildsModel_WhenFamilyOwnedHierarchyUsesTablePerConcreteType()
    {
        // Arrange
        await using var provider = BuildProvider<TablePerConcreteTypeDbContext>(TablePerConcreteTypeDbContext.Schema);
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TablePerConcreteTypeDbContext>();

        // Act
        var model = context.Model;

        // Assert
        model.FindEntityType(typeof(InheritanceDerived)).ShouldNotBeNull();
    }

    [Test]
    public async Task Customize_BuildsModel_WhenOwnedEntitiesHaveOwnTablesAndKeys()
    {
        // Arrange
        await using var provider = BuildProvider<OwnedLinesDbContext>(OwnedLinesDbContext.Schema);
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<OwnedLinesDbContext>();

        // Act
        var model = context.Model;

        // Assert
        model.FindEntityType(typeof(OwnedNote)).ShouldNotBeNull();
    }

    [Test]
    public async Task Customize_BuildsModel_WhenTablePerTypeAndAlternateOwnershipKeyAreNotFamilyOwned()
    {
        // Arrange
        await using var provider = BuildProvider<NonFamilyDbContext>(NonFamilyDbContext.Schema);
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<NonFamilyDbContext>();

        // Act
        var model = context.Model;

        // Assert
        model.FindEntityType(typeof(PlainDerived)).ShouldNotBeNull();
        model.FindEntityType(typeof(AlternateKeyNote)).ShouldNotBeNull();
    }

    private static ServiceProvider BuildProvider<TContext>(string schema)
        where TContext : ModuleDbContext
    {
        var services = new ServiceCollection();
        services.AddFakeLogging();
        services.AddSingleton(_ => NpgsqlDataSource.Create(UnusedConnectionString));
        services.AddSingleton<TimeProvider>(new FakeTimeProvider());
        services.AddBuildingBlocksInfrastructure();
        services.AddModuleDbContext<TContext>(schema, schema);
        return services.BuildServiceProvider();
    }

    private static bool IsFamilyOwnedRoot(IEntityType entityType) =>
        typeof(IFamilyOwned).IsAssignableFrom(entityType.ClrType)
        && !entityType.IsOwned()
        && entityType.BaseType is null;
}
