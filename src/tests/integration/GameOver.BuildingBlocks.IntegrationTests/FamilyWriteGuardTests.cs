using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.BuildingBlocks.IntegrationTests.TestModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.BuildingBlocks.IntegrationTests;

public sealed class FamilyWriteGuardTests : DataTestBase
{
    private readonly Guid _otherFamilyId = Guid.CreateVersion7();

    [Test]
    public async Task SaveChanges_Throws_WhenAddedItemBelongsToOtherFamily()
    {
        // Arrange
        await using var scope = CreateScope(FamilyId);
        Context(scope).Items.Add(TestItem.Create("x", _otherFamilyId));

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
    }

    [Test]
    public async Task SaveChanges_ReportsOnlyEntityType_WhenItemBelongsToOtherFamily()
    {
        // Arrange
        await using var scope = CreateScope(FamilyId);
        Context(scope).Items.Add(TestItem.Create("x", _otherFamilyId));

        // Act
        var save = Save(scope);

        // Assert
        var exception = await Should.ThrowAsync<InvalidOperationException>(save);
        exception.Message.ShouldContain(nameof(TestItem));
        exception.Message.ShouldNotContain(_otherFamilyId.ToString());
        exception.Message.ShouldNotContain(FamilyId.ToString());
    }

    [Test]
    public async Task SaveChanges_Throws_WhenCallerIsAnonymous()
    {
        // Arrange
        await using var scope = CreateAnonymousScope();
        Context(scope).Items.Add(TestItem.Create("x", FamilyId));

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenModifiedItemBelongsToOtherFamily()
    {
        // Arrange
        var foreign = TestItem.Create("x", _otherFamilyId);
        await Seed(foreign);
        await using var scope = CreateScope(FamilyId);
        Context(scope).Items.Attach(foreign);
        foreign.Rename("y");

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenFamilyIdIsChangedToOtherFamily()
    {
        // Arrange
        var own = TestItem.Create("x", FamilyId);
        await Seed(own);
        await using var scope = CreateScope(FamilyId);
        var tracked = await Context(scope).Items.SingleAsync(item => item.Id == own.Id);
        Context(scope).Entry(tracked).Property(nameof(TestItem.FamilyId)).CurrentValue = _otherFamilyId;

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenDeletedItemBelongsToOtherFamily()
    {
        // Arrange
        var foreign = TestItem.Create("x", _otherFamilyId);
        await Seed(foreign);
        await using var scope = CreateScope(FamilyId);
        Context(scope).Items.Remove(foreign);

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenModifiedItemOfOtherFamilyIsRelabeledToCallerFamily()
    {
        // Arrange
        var foreign = TestItem.Create("x", _otherFamilyId);
        await Seed(foreign);
        await using var scope = CreateScope(FamilyId);
        var entry = Context(scope).Items.Attach(foreign);
        entry.Property(nameof(TestItem.FamilyId)).CurrentValue = FamilyId;
        foreign.Rename("y");

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
        var storedName = await StoredName(foreign.Id, _otherFamilyId);
        storedName.ShouldBe("x");
    }

    [Test]
    public async Task SaveChanges_Throws_WhenDeletedItemOfOtherFamilyIsRelabeledToCallerFamily()
    {
        // Arrange
        var foreign = TestItem.Create("x", _otherFamilyId);
        await Seed(foreign);
        await using var scope = CreateScope(FamilyId);
        var entry = Context(scope).Items.Attach(foreign);
        entry.Property(nameof(TestItem.FamilyId)).CurrentValue = FamilyId;
        Context(scope).Items.Remove(foreign);

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
        var storedName = await StoredName(foreign.Id, _otherFamilyId);
        storedName.ShouldBe("x");
    }

    [Test]
    public async Task SaveChanges_Throws_WhenNewRootIsRelabeledToOtherFamilyAndItemOfThatFamilyIsModified()
    {
        // Arrange
        var foreign = TestItem.Create("x", _otherFamilyId);
        await Seed(foreign);
        var group = TestGroup.Create();
        await using var scope = CreateScope(FamilyId);
        var context = Context(scope);
        context.Groups.Add(group);
        context.Entry(group).Property(nameof(TestGroup.FamilyId)).CurrentValue = _otherFamilyId;
        context.Items.Attach(foreign);
        foreign.Rename("y");

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
        var storedName = await StoredName(foreign.Id, _otherFamilyId);
        storedName.ShouldBe("x");
    }

    [Test]
    public async Task SaveChanges_Throws_WhenNewRootClaimsIdOfOtherFamilyAndItemOfThatFamilyIsModified()
    {
        // Arrange
        await SeedGroup(_otherFamilyId);
        var foreign = TestItem.Create("x", _otherFamilyId);
        await Seed(foreign);
        var group = TestGroup.Create();
        await using var scope = CreateScope(FamilyId);
        var context = Context(scope);
        context.Groups.Add(group);
        context.Entry(group).Property(nameof(TestGroup.Id)).CurrentValue = _otherFamilyId;
        context.Entry(group).Property(nameof(TestGroup.FamilyId)).CurrentValue = _otherFamilyId;
        context.Items.Attach(foreign);
        foreign.Rename("y");

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<DbUpdateException>(save);
        var storedName = await StoredName(foreign.Id, _otherFamilyId);
        storedName.ShouldBe("x");
        var storedGroupCount = await StoredGroupCount(_otherFamilyId);
        storedGroupCount.ShouldBe(1);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenNewRootFamilyIdDiffersFromItsId()
    {
        // Arrange
        var group = TestGroup.Create();
        await using var scope = CreateScopeWithoutFamilies();
        var context = Context(scope);
        context.Groups.Add(group);
        context.Entry(group).Property(nameof(TestGroup.FamilyId)).CurrentValue = _otherFamilyId;

        // Act
        var save = Save(scope);

        // Assert
        var exception = await Should.ThrowAsync<InvalidOperationException>(save);
        exception.Message.ShouldContain(nameof(TestGroup));
        exception.Message.ShouldNotContain(_otherFamilyId.ToString());
        var storedGroupCount = await StoredGroupCount(group.Id);
        storedGroupCount.ShouldBe(0);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenNewRootFamilyIdIsRelabeledToCallerFamily()
    {
        // Arrange
        var group = TestGroup.Create();
        await using var scope = CreateScope(FamilyId);
        var context = Context(scope);
        context.Groups.Add(group);
        context.Entry(group).Property(nameof(TestGroup.FamilyId)).CurrentValue = FamilyId;

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
        var storedGroupCount = await StoredGroupCount(group.Id);
        storedGroupCount.ShouldBe(0);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenNewRootFamilyIdDiffersFromItsIdAndItemOfThatFamilyIsAdded()
    {
        // Arrange
        var group = TestGroup.Create();
        await using var scope = CreateScopeWithoutFamilies();
        var context = Context(scope);
        context.AddRange(group, TestItem.Create("x", _otherFamilyId));
        context.Entry(group).Property(nameof(TestGroup.FamilyId)).CurrentValue = _otherFamilyId;

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
        var storedGroupCount = await StoredGroupCount(group.Id);
        storedGroupCount.ShouldBe(0);
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenDetachedItemFamilyIdDiffersFromStoredRowOnDelete()
    {
        // Arrange
        var foreign = TestItem.Create("x", _otherFamilyId);
        await Seed(foreign);
        var tampered = await LoadWithFamilyId(foreign.Id, _otherFamilyId, FamilyId);
        await using var scope = CreateScope(FamilyId);
        Context(scope).Items.Remove(tampered);

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        var storedName = await StoredName(foreign.Id, _otherFamilyId);
        storedName.ShouldBe("x");
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenDetachedItemFamilyIdDiffersFromStoredRowOnUpdate()
    {
        // Arrange
        var foreign = TestItem.Create("x", _otherFamilyId);
        await Seed(foreign);
        var tampered = await LoadWithFamilyId(foreign.Id, _otherFamilyId, FamilyId);
        await using var scope = CreateScope(FamilyId);
        Context(scope).Items.Attach(tampered);
        tampered.Rename("y");

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        var storedName = await StoredName(foreign.Id, _otherFamilyId);
        storedName.ShouldBe("x");
    }

    [Test]
    public async Task SaveChanges_Saves_WhenFamilyIdChangesBetweenCallerFamilies()
    {
        // Arrange
        var item = TestItem.Create("x", FamilyId);
        await Seed(item);
        await using var scope = CreateScope(FamilyId, _otherFamilyId);
        var tracked = await Context(scope).Items.SingleAsync(row => row.Id == item.Id);
        Context(scope).Entry(tracked).Property(nameof(TestItem.FamilyId)).CurrentValue = _otherFamilyId;

        // Act
        await Save(scope);

        // Assert
        var storedNameInOtherFamily = await StoredName(item.Id, _otherFamilyId);
        storedNameInOtherFamily.ShouldBe("x");
        var storedNameInOwnFamily = await StoredName(item.Id, FamilyId);
        storedNameInOwnFamily.ShouldBeNull();
    }

    [Test]
    public async Task SaveChanges_Throws_WhenSynchronousSaveTargetsOtherFamily()
    {
        // Arrange
        await using var scope = CreateScope(FamilyId);
        var context = Context(scope);
        context.Items.Add(TestItem.Create("x", _otherFamilyId));

        // Act
        var save = SynchronousSave(context);

        // Assert
        save.ShouldThrow<InvalidOperationException>().Message.ShouldContain(nameof(TestItem));
    }

    [Test]
    public async Task SaveChanges_Saves_WhenSynchronousSaveTargetsCallerFamily()
    {
        // Arrange
        var item = TestItem.Create("x", FamilyId);
        await using var scope = CreateScope(FamilyId);
        var context = Context(scope);
        context.Items.Add(item);

        // Act
        context.SaveChanges();

        // Assert
        var storedName = await StoredName(item.Id, FamilyId);
        storedName.ShouldBe("x");
    }

    [Test]
    public async Task SaveChanges_Throws_WhenContextIsNotModuleDbContext()
    {
        // Arrange
        await using var context = new PlainDbContext();
        context.Rows.Add(new PlainRow { Id = Guid.CreateVersion7() });

        // Act
        var save = SynchronousSave(context);

        // Assert
        save.ShouldThrow<InvalidOperationException>().Message.ShouldContain(nameof(ModuleDbContext));
    }

    [Test]
    public async Task SaveChangesAsync_Throws_WhenContextIsNotModuleDbContext()
    {
        // Arrange
        await using var context = new PlainDbContext();
        context.Rows.Add(new PlainRow { Id = Guid.CreateVersion7() });

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        var exception = await Should.ThrowAsync<InvalidOperationException>(save);
        exception.Message.ShouldContain(nameof(ModuleDbContext));
    }

    [Test]
    public async Task SaveChanges_Saves_WhenItemBelongsToCallerFamily()
    {
        // Arrange
        var item = TestItem.Create("x", FamilyId);
        await using var scope = CreateScope(FamilyId);
        Context(scope).Items.Add(item);

        // Act
        await Save(scope);

        // Assert
        var exists = await Exists(item.Id, FamilyId);
        exists.ShouldBeTrue();
    }

    [Test]
    public async Task SaveChanges_Saves_WhenNewRootAndItsItemAreAddedByParentWithoutFamilies()
    {
        // Arrange
        var group = TestGroup.Create();
        var item = TestItem.Create("x", group.Id);
        await using var scope = CreateScopeWithoutFamilies();
        Context(scope).AddRange(group, item);

        // Act
        await Save(scope);

        // Assert
        var exists = await Exists(item.Id, group.Id);
        exists.ShouldBeTrue();
    }

    [Test]
    public async Task SaveChanges_Throws_WhenNewRootIsAddedByAnonymousCaller()
    {
        // Arrange
        var group = TestGroup.Create();
        await using var scope = CreateAnonymousScope();
        Context(scope).AddRange(group, TestItem.Create("x", group.Id));

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenNewRootIsAddedByDeviceCaller()
    {
        // Arrange
        var group = TestGroup.Create();
        await using var scope = CreateDeviceScope();
        Context(scope).AddRange(group, TestItem.Create("x", group.Id));

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenNewRootIsAddedByDeviceCallerWithFamily()
    {
        // Arrange
        var group = TestGroup.Create();
        await using var scope = CreateDeviceScope(FamilyId);
        Context(scope).AddRange(group, TestItem.Create("x", group.Id));

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenNewRootIsAddedBySystemCaller()
    {
        // Arrange
        var group = TestGroup.Create();
        await using var scope = CreateSystemScope(FamilyId);
        Context(scope).AddRange(group, TestItem.Create("x", group.Id));

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenNewRootFamilyIdDiffersFromItsIdAndCallerIsDeviceOfThatFamily()
    {
        // Arrange
        var group = TestGroup.Create();
        await using var scope = CreateDeviceScope(FamilyId);
        var context = Context(scope);
        context.Groups.Add(group);
        context.Entry(group).Property(nameof(TestGroup.FamilyId)).CurrentValue = FamilyId;

        // Act
        var save = Save(scope);

        // Assert
        var exception = await Should.ThrowAsync<InvalidOperationException>(save);
        exception.Message.ShouldContain("its own ID");
        var storedGroupCount = await StoredGroupCount(group.Id);
        storedGroupCount.ShouldBe(0);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenNewRootFamilyIdDiffersFromItsIdAndCallerIsAnonymous()
    {
        // Arrange
        var group = TestGroup.Create();
        await using var scope = CreateAnonymousScope();
        var context = Context(scope);
        context.Groups.Add(group);
        context.Entry(group).Property(nameof(TestGroup.FamilyId)).CurrentValue = _otherFamilyId;

        // Act
        var save = Save(scope);

        // Assert
        var exception = await Should.ThrowAsync<InvalidOperationException>(save);
        exception.Message.ShouldContain("its own ID");
        var storedGroupCount = await StoredGroupCount(group.Id);
        storedGroupCount.ShouldBe(0);
    }

    [Test]
    public async Task SaveChanges_Saves_WhenNewRootFamilyIdEqualsItsIdAndIsAmongDeviceFamilies()
    {
        // Arrange
        var group = TestGroup.Create();
        await using var scope = CreateDeviceScope(group.Id);
        Context(scope).Groups.Add(group);

        // Act
        await Save(scope);

        // Assert
        var storedGroupCount = await StoredGroupCount(group.Id);
        storedGroupCount.ShouldBe(1);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenItemOfNewFamilyIsAddedWithoutRoot()
    {
        // Arrange
        await using var scope = CreateScopeWithoutFamilies();
        Context(scope).Items.Add(TestItem.Create("x", _otherFamilyId));

        // Act
        var save = Save(scope);

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
    }

    private static TestDbContext Context(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<TestDbContext>();

    private static Action SynchronousSave(DbContext context) => () => context.SaveChanges();

    private static Task Save(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredKeyedService<IUnitOfWork>(ModuleKey).SaveChanges(default);

    private async Task<bool> Exists(Guid itemId, Guid familyId) => await StoredName(itemId, familyId) is not null;

    private async Task<string?> StoredName(Guid itemId, Guid familyId)
    {
        await using var scope = CreateScope(familyId);
        return await Context(scope)
            .Items.Where(item => item.Id == itemId)
            .Select(item => item.Name)
            .SingleOrDefaultAsync();
    }

    private async Task<int> StoredGroupCount(Guid groupId)
    {
        await using var scope = CreateScope(groupId);
        return await Context(scope).Groups.CountAsync(group => group.Id == groupId);
    }

    // A stored root with a chosen ID, created through a device scope of that same family.
    private async Task SeedGroup(Guid id)
    {
        await using var scope = CreateDeviceScope(id);
        var context = Context(scope);
        var group = TestGroup.Create();
        context.Groups.Add(group);
        context.Entry(group).Property(nameof(TestGroup.Id)).CurrentValue = id;
        context.Entry(group).Property(nameof(TestGroup.FamilyId)).CurrentValue = id;
        await Save(scope);
    }

    // A detached copy of a stored item whose FamilyId no longer matches the stored row.
    private async Task<TestItem> LoadWithFamilyId(Guid itemId, Guid storedFamilyId, Guid familyId)
    {
        await using var scope = CreateScope(storedFamilyId);
        var context = Context(scope);
        var item = await context.Items.SingleAsync(row => row.Id == itemId);
        context.Entry(item).Property(nameof(TestItem.FamilyId)).CurrentValue = familyId;
        context.Entry(item).State = EntityState.Detached;
        return item;
    }

    // The model is built without connecting, and the guard refuses before any command is sent.
    private sealed class PlainDbContext : DbContext
    {
        public DbSet<PlainRow> Rows => Set<PlainRow>();

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
            optionsBuilder.UseNpgsql("Host=localhost;Database=unused").AddInterceptors(new FamilyWriteGuard());
    }

    private sealed class PlainRow
    {
        public Guid Id { get; init; }
    }
}
