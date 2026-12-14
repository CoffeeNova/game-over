using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.IntegrationTests.TestModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace GameOver.BuildingBlocks.IntegrationTests;

public sealed class OwnedEntityWriteTests
{
    private readonly Guid _callerFamilyId = Guid.CreateVersion7();
    private readonly Guid _otherFamilyId = Guid.CreateVersion7();
    private readonly Guid _rootId = Guid.CreateVersion7();
    private readonly Guid _lineId = Guid.CreateVersion7();
    private readonly Guid _noteId = Guid.CreateVersion7();
    private readonly Guid _ownRootId = Guid.CreateVersion7();
    private readonly Guid _ownLineId = Guid.CreateVersion7();
    private readonly Guid _ownNoteId = Guid.CreateVersion7();
    private NpgsqlDataSource? _dataSource;
    private ServiceProvider? _services;

    [SetUp]
    public async Task SetUpServices()
    {
        _dataSource = NpgsqlDataSource.Create(PostgresFixture.ConnectionString);
        var services = new ServiceCollection();
        services.AddFakeLogging();
        services.AddSingleton(_dataSource);
        services.AddSingleton<TimeProvider>(new FakeTimeProvider());
        services.AddBuildingBlocksInfrastructure();
        services.AddModuleDbContext<OwnedLinesDbContext>(OwnedLinesDbContext.Schema, "owned");
        _services = services.BuildServiceProvider();

        // EnsureCreated does nothing when the database already has tables, so the schema is created from the script.
        await using var scope = _services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<OwnedLinesDbContext>().Database;
        await database.ExecuteSqlRawAsync($"DROP SCHEMA IF EXISTS {OwnedLinesDbContext.Schema} CASCADE");
        await database.ExecuteSqlRawAsync(database.GenerateCreateScript());
    }

    [TearDown]
    public async Task TearDownServices()
    {
        if (_services is not null)
            await _services.DisposeAsync();
        if (_dataSource is not null)
            await _dataSource.DisposeAsync();
    }

    // The database layer: a detached root with a tampered FamilyId is never a match for the stored row, even when only
    // owned entities in other tables change and the root row itself is not part of the save.
    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenDetachedOwnedLineOfOtherFamilyIsModifiedWithTamperedRootFamilyId()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var root = AttachRoot(context, _callerFamilyId);
        root.Lines.Single().Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenOwnedLineIsAddedToDetachedRootWithTamperedFamilyId()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var root = AttachRoot(context, _callerFamilyId);
        root.Lines.Add(new OwnedLine { Id = Guid.CreateVersion7(), Text = "new" });

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenOwnedLineIsRemovedFromDetachedRootWithTamperedFamilyId()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var root = AttachRoot(context, _callerFamilyId);
        root.Lines.Clear();

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenNestedOwnedNoteIsModifiedWithTamperedRootFamilyId()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var root = AttachRoot(context, _callerFamilyId);
        root.Lines.Single().Notes.Single().Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenOwnedDetailIsModifiedWithTamperedRootFamilyId()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var root = AttachRoot(context, _callerFamilyId);
        root.Detail!.Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenOwnedSettingsOfRootRowAreModifiedWithTamperedFamilyId()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var root = AttachRoot(context, _callerFamilyId);
        root.Settings!.Theme = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenDetachedRootWithTamperedFamilyIdIsRemoved()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var root = AttachRoot(context, _callerFamilyId);
        context.Roots.Remove(root);

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenSynchronousSaveModifiesOwnedLineWithTamperedRootFamilyId()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var root = AttachRoot(context, _callerFamilyId);
        root.Lines.Single().Text = "y";

        // Act
        Action save = () => context.SaveChanges();

        // Assert
        save.ShouldThrow<DbUpdateConcurrencyException>();
        await AssertOtherFamilyRootUnchanged();
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenOwnedLineIsModifiedWithTamperedRootFamilyIdInsideTransaction()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        await using var transaction = await context.Database.BeginTransactionAsync();
        var root = AttachRoot(context, _callerFamilyId);
        root.Lines.Single().Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        var texts = await context
            .Database.SqlQuery<string>($"SELECT text AS \"Value\" FROM owned_test.lines")
            .ToListAsync();
        texts.ShouldBe(["x"]);
    }

    [Test]
    public async Task SaveChanges_Throws_WhenOwnedLineOfTrackedRootOfOtherFamilyIsModified()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var root = AttachRoot(context, _otherFamilyId);
        root.Lines.Single().Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    [Test]
    public async Task SaveChanges_Throws_WhenOwnedLineOfOtherFamilyIsModifiedWithoutTrackingItsRoot()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var line = TrackLineWithoutRoot(context, EntityState.Modified);
        line.Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    [Test]
    public async Task SaveChanges_Throws_WhenOwnedLineOfOtherFamilyIsDeletedWithoutTrackingItsRoot()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        TrackLineWithoutRoot(context, EntityState.Deleted);

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    // The foreign line is stored under a root of another family, but the in-memory graph places it under a root of the
    // caller's family: only the stored owner decides, and the line's own foreign key is part of the database match.
    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenForeignOwnedLineIsModifiedThroughRootOfCallerFamily()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await SeedOwnRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var line = AttachOwnRootWithForeignLine(context);
        line.Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenForeignOwnedLineIsRemovedThroughRootOfCallerFamily()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await SeedOwnRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var line = AttachOwnRootWithForeignLine(context);
        context.Roots.Local.Single().Lines.Remove(line);

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenForeignNestedNoteIsModifiedThroughLineOfCallerFamily()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await SeedOwnRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var own = BuildOwnRoot();
        var foreignNote = new OwnedNote { Id = _noteId, Text = "x" };
        own.Lines.Single().Notes.Add(foreignNote);
        context.Roots.Attach(own);
        foreignNote.Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    // The note really belongs to the foreign line, so its own link is true; only the line's link to the root is false.
    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenNoteOfForeignLineIsModifiedThroughSpoofedLine()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await SeedOwnRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var line = AttachOwnRootWithForeignLine(context);
        line.Notes.Single().Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenForeignOwnedLineIsMovedToRootOfCallerFamily()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await SeedOwnRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var foreignRoot = AttachRoot(context, _callerFamilyId);
        var own = context.Roots.Attach(BuildOwnRoot()).Entity;
        var line = foreignRoot.Lines.Single();
        foreignRoot.Lines.Remove(line);
        own.Lines.Add(line);

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    [Test]
    public async Task SaveChanges_Throws_WhenForeignOwnedLineIsMovedToRootOfCallerFamilyWithoutTrackingItsOriginalRoot()
    {
        // Arrange
        await SeedRoot(_otherFamilyId);
        await SeedOwnRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var own = BuildOwnRoot();
        var line = new OwnedLine { Id = _lineId, Text = "x" };
        own.Lines.Add(line);
        context.Roots.Attach(own);
        var foreignKey = context.Entry(line).Metadata.FindOwnership()!.Properties.Single();
        context.Entry(line).Property(foreignKey.Name).OriginalValue = _rootId;
        line.Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
        await AssertOtherFamilyRootUnchanged();
    }

    [Test]
    public async Task SaveChanges_Saves_WhenOwnedLineIsMovedBetweenRootsOfCallerFamily()
    {
        // Arrange
        await SeedRoot(_callerFamilyId);
        await SeedOwnRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var roots = await context.Roots.ToListAsync();
        var source = roots.Single(root => root.Id == _rootId);
        var target = roots.Single(root => root.Id == _ownRootId);
        var line = source.Lines.Single();
        source.Lines.Remove(line);
        target.Lines.Add(line);

        // Act
        await context.SaveChangesAsync();

        // Assert
        var storedSource = await StoredRoot(_callerFamilyId, _rootId);
        storedSource.Lines.ShouldBeEmpty();
        var storedTarget = await StoredRoot(_callerFamilyId, _ownRootId);
        storedTarget.Lines.Select(row => row.Id).ShouldContain(_lineId);
    }

    [Test]
    public async Task SaveChanges_Saves_WhenOwnedEntitiesOfCallerFamilyAreChanged()
    {
        // Arrange
        await SeedRoot(_callerFamilyId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var root = await context.Roots.SingleAsync();
        root.Lines.Single().Notes.Single().Text = "y";
        root.Lines.Add(new OwnedLine { Id = Guid.CreateVersion7(), Text = "new" });
        root.Detail = null;

        // Act
        await context.SaveChangesAsync();

        // Assert
        var stored = await StoredRoot(_callerFamilyId);
        stored.Lines.Select(line => line.Text).ShouldBe(["x", "new"], ignoreOrder: true);
        stored.Lines.Single(line => line.Text == "x").Notes.Single().Text.ShouldBe("y");
        stored.Detail.ShouldBeNull();
    }

    [Test]
    public async Task SaveChanges_Saves_WhenDetachedRootOfCallerFamilyHasOwnedLineRemoved()
    {
        // Arrange
        await SeedRoot(_callerFamilyId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = Context(scope);
        var root = AttachRoot(context, _callerFamilyId);
        root.Lines.Clear();

        // Act
        await context.SaveChangesAsync();

        // Assert
        var storedRoot = await StoredRoot(_callerFamilyId);
        storedRoot.Lines.ShouldBeEmpty();
    }

    [Test]
    public async Task SaveChanges_Saves_WhenOwnedLineIsModifiedAndRootMovesBetweenCallerFamilies()
    {
        // Arrange
        await SeedRoot(_callerFamilyId);
        await using var scope = CreateScope(_callerFamilyId, _otherFamilyId);
        var context = Context(scope);
        var root = await context.Roots.SingleAsync();
        context.Entry(root).Property(nameof(OwnedLinesRoot.FamilyId)).CurrentValue = _otherFamilyId;
        root.Lines.Single().Text = "y";

        // Act
        await context.SaveChangesAsync();

        // Assert
        var storedRoot = await StoredRoot(_otherFamilyId);
        storedRoot.Lines.Single().Text.ShouldBe("y");
    }

    private OwnedLinesRoot BuildRoot(Guid familyId) => BuildRoot(familyId, _rootId, _lineId, _noteId);

    private OwnedLinesRoot BuildOwnRoot() => BuildRoot(_callerFamilyId, _ownRootId, _ownLineId, _ownNoteId);

    private static OwnedLinesRoot BuildRoot(Guid familyId, Guid rootId, Guid lineId, Guid noteId)
    {
        var line = new OwnedLine { Id = lineId, Text = "x" };
        line.Notes.Add(new OwnedNote { Id = noteId, Text = "x" });
        return new OwnedLinesRoot
        {
            Id = rootId,
            FamilyId = familyId,
            Detail = new OwnedDetail { Text = "x" },
            Settings = new OwnedSettings { Theme = "x" },
            Lines = { line },
        };
    }

    // The caller's own root with a detached copy of the foreign line (and its note) in its collection: the keys match
    // the stored foreign rows, the foreign keys name the caller's root. Returns the foreign line, still unchanged.
    private OwnedLine AttachOwnRootWithForeignLine(OwnedLinesDbContext context)
    {
        var own = BuildOwnRoot();
        var line = new OwnedLine { Id = _lineId, Text = "x" };
        line.Notes.Add(new OwnedNote { Id = _noteId, Text = "x" });
        own.Lines.Add(line);
        context.Roots.Attach(own);
        return line;
    }

    private OwnedLinesRoot AttachRoot(OwnedLinesDbContext context, Guid familyId) =>
        context.Roots.Attach(BuildRoot(familyId)).Entity;

    // The foreign key to the stored root of another family is set by hand: no root entry exists in the tracker.
    private OwnedLine TrackLineWithoutRoot(OwnedLinesDbContext context, EntityState state)
    {
        var line = new OwnedLine { Id = _lineId, Text = "x" };
        var entry = context.Entry(line);
        entry.State = state;
        var foreignKey = entry.Metadata.FindOwnership()!.Properties.Single();
        entry.Property(foreignKey.Name).CurrentValue = _rootId;
        return line;
    }

    private async Task SeedRoot(Guid familyId) => await Seed(BuildRoot(familyId), familyId);

    private async Task SeedOwnRoot() => await Seed(BuildOwnRoot(), _callerFamilyId);

    private async Task Seed(OwnedLinesRoot root, Guid familyId)
    {
        await using var scope = CreateScope(familyId);
        var context = Context(scope);
        context.Roots.Add(root);
        await context.SaveChangesAsync();
    }

    private async Task<OwnedLinesRoot> StoredRoot(Guid familyId) => await StoredRoot(familyId, _rootId);

    private async Task<OwnedLinesRoot> StoredRoot(Guid familyId, Guid rootId)
    {
        await using var scope = CreateScope(familyId);
        return await Context(scope).Roots.AsNoTracking().SingleAsync(root => root.Id == rootId);
    }

    private async Task AssertOtherFamilyRootUnchanged()
    {
        var stored = await StoredRoot(_otherFamilyId);
        stored.Lines.Select(line => line.Text).ShouldBe(["x"]);
        stored.Lines.Single().Notes.Select(note => note.Text).ShouldBe(["x"]);
        stored.Detail!.Text.ShouldBe("x");
        stored.Settings!.Theme.ShouldBe("x");
    }

    private static OwnedLinesDbContext Context(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<OwnedLinesDbContext>();

    private AsyncServiceScope CreateScope(params Guid[] familyIds)
    {
        var scope = _services!.CreateAsyncScope();
        scope
            .ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(new ParentCaller(Guid.NewGuid()), familyIds);
        return scope;
    }
}
