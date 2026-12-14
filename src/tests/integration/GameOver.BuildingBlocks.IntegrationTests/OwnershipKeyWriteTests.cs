using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.BuildingBlocks.IntegrationTests.TestModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace GameOver.BuildingBlocks.IntegrationTests;

public sealed class OwnershipKeyWriteTests
{
    private readonly Guid _callerFamilyId = Guid.CreateVersion7();
    private readonly Guid _otherFamilyId = Guid.CreateVersion7();
    private readonly Guid _foreignRootId = Guid.CreateVersion7();
    private readonly Guid _foreignCode = Guid.CreateVersion7();
    private readonly Guid _ownRootId = Guid.CreateVersion7();
    private readonly Guid _ownCode = Guid.CreateVersion7();
    private readonly Guid _childId = Guid.CreateVersion7();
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
        services.AddModuleDbContext<AlternateKeyChildrenDbContext>(AlternateKeyChildrenDbContext.Schema, "alt_key");
        services.AddModuleDbContext<FamilyKeyRootDbContext>(FamilyKeyRootDbContext.Schema, "family_key");
        services.AddModuleDbContext<KeyTokenLinesDbContext>(KeyTokenLinesDbContext.Schema, "key_token");
        services.AddModuleDbContext<FamilyAlternateKeyDbContext>(FamilyAlternateKeyDbContext.Schema, "family_alt_key");
        _services = services.BuildServiceProvider();
        await using var scope = _services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<AlternateKeyChildrenDbContext>().Database;
        await database.ExecuteSqlRawAsync($"DROP SCHEMA IF EXISTS {AlternateKeyChildrenDbContext.Schema} CASCADE");
        await database.ExecuteSqlRawAsync($"DROP SCHEMA IF EXISTS {FamilyKeyRootDbContext.Schema} CASCADE");
        await database.ExecuteSqlRawAsync($"DROP SCHEMA IF EXISTS {KeyTokenLinesDbContext.Schema} CASCADE");
        await database.ExecuteSqlRawAsync($"DROP SCHEMA IF EXISTS {FamilyAlternateKeyDbContext.Schema} CASCADE");
        await CreateTables<AlternateKeyChildrenDbContext>();
        await CreateTables<FamilyKeyRootDbContext>();
        await CreateTables<KeyTokenLinesDbContext>();
        await CreateTables<FamilyAlternateKeyDbContext>();
    }

    [TearDown]
    public async Task TearDownServices()
    {
        if (_services is not null)
            await _services.DisposeAsync();
        if (_dataSource is not null)
            await _dataSource.DisposeAsync();
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenForeignChildIsModifiedThroughRootWithSpoofedAlternateKey()
    {
        // Arrange
        await SeedAlternateKeyRoots();
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<AlternateKeyChildrenDbContext>();
        var child = AttachSpoofedAlternateKeyRoot(context);
        child.Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        var storedForeignChildTexts = await StoredForeignChildTexts();
        storedForeignChildTexts.ShouldBe(["x"]);
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenChildIsAddedToForeignRootThroughRootWithSpoofedAlternateKey()
    {
        // Arrange
        await SeedAlternateKeyRoots();
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<AlternateKeyChildrenDbContext>();
        var spoofed = SpoofedAlternateKeyRoot();
        context.Roots.Attach(spoofed);
        spoofed.Children.Add(
            new AltKeyChild
            {
                Id = Guid.CreateVersion7(),
                RootCode = _foreignCode,
                Text = "new",
            }
        );
        context.ChangeTracker.DetectChanges();

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<Exception>(save);
        var storedForeignChildTexts = await StoredForeignChildTexts();
        storedForeignChildTexts.ShouldBe(["x"]);
    }

    [Test]
    public async Task SaveChanges_Saves_WhenLineOfRootWithFamilyIdAsPrimaryKeyIsModified()
    {
        // Arrange
        await SeedFamilyKeyRoot(_callerFamilyId, Guid.CreateVersion7());
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyKeyRootDbContext>();
        var root = await context.Roots.SingleAsync();
        root.Lines.Single().Text = "y";

        // Act
        await context.SaveChangesAsync();

        // Assert
        var storedFamilyKeyLineTexts = await StoredFamilyKeyLineTexts(_callerFamilyId);
        storedFamilyKeyLineTexts.ShouldBe(["y"]);
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenForeignLineIsModifiedThroughRootWithFamilyIdAsPrimaryKey()
    {
        // Arrange
        await SeedFamilyKeyRoot(_otherFamilyId, _childId);
        await SeedFamilyKeyRoot(_callerFamilyId, Guid.CreateVersion7());
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyKeyRootDbContext>();
        var spoofed = new FamilyKeyRoot { FamilyId = _callerFamilyId };
        var line = new FamilyKeyLine
        {
            Id = _childId,
            RootFamilyId = _callerFamilyId,
            Text = "x",
        };
        spoofed.Lines.Add(line);
        context.Roots.Attach(spoofed);
        line.Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        var storedFamilyKeyLineTexts = await StoredFamilyKeyLineTexts(_otherFamilyId);
        storedFamilyKeyLineTexts.ShouldBe(["x"]);
    }

    [Test]
    public async Task SaveChanges_Saves_WhenNoteBelowLineWithPrimaryKeyTokenIsModified()
    {
        // Arrange
        await SeedKeyTokenRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<KeyTokenLinesDbContext>();
        var root = await context.Roots.SingleAsync();
        root.Lines.Single().Notes.Single().Text = "y";

        // Act
        await context.SaveChangesAsync();

        // Assert
        var storedKeyTokenTexts = await StoredKeyTokenTexts();
        storedKeyTokenTexts.ShouldBe(("x", "y"));
    }

    [Test]
    public async Task SaveChanges_Saves_WhenLineWithPrimaryKeyTokenIsModified()
    {
        // Arrange
        await SeedKeyTokenRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<KeyTokenLinesDbContext>();
        var root = await context.Roots.SingleAsync();
        root.Lines.Single().Text = "y";

        // Act
        await context.SaveChangesAsync();

        // Assert
        var storedKeyTokenTexts = await StoredKeyTokenTexts();
        storedKeyTokenTexts.ShouldBe(("y", "x"));
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenForeignChildIsModifiedThroughSpoofedAlternateKeyOnSynchronousSave()
    {
        // Arrange
        await SeedAlternateKeyRoots();
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<AlternateKeyChildrenDbContext>();
        var child = AttachSpoofedAlternateKeyRoot(context);
        child.Text = "y";

        // Act
        Action save = () => context.SaveChanges();

        // Assert
        save.ShouldThrow<DbUpdateConcurrencyException>();
        var storedForeignChildTexts = await StoredForeignChildTexts();
        storedForeignChildTexts.ShouldBe(["x"]);
    }

    [Test]
    public async Task SaveChanges_RollsBackEverything_WhenSpoofedAlternateKeyWriteIsSavedWithNewOwnRoot()
    {
        // Arrange
        await SeedAlternateKeyRoots();
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<AlternateKeyChildrenDbContext>();
        var child = AttachSpoofedAlternateKeyRoot(context);
        child.Text = "y";
        context.Roots.Add(
            new AltKeyRoot
            {
                Id = Guid.CreateVersion7(),
                FamilyId = _callerFamilyId,
                Code = Guid.CreateVersion7(),
            }
        );

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        var storedForeignChildTexts = await StoredForeignChildTexts();
        storedForeignChildTexts.ShouldBe(["x"]);
        var storedOwnRootIds = await StoredOwnRootIds();
        storedOwnRootIds.ShouldBe([_ownRootId]);
    }

    [Test]
    public async Task SaveChanges_Saves_WhenOwnChildOfRootWithAlternateKeyIsModifiedAndAnotherIsAdded()
    {
        // Arrange
        await SeedAlternateKeyRoots();
        await SeedOwnChild();
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<AlternateKeyChildrenDbContext>();
        var root = await context.Roots.SingleAsync();
        root.Children.Single().Text = "y";
        root.Children.Add(OwnChild("new"));

        // Act
        await context.SaveChangesAsync();

        // Assert
        var storedOwnChildTexts = await StoredOwnChildTexts();
        storedOwnChildTexts.Order().ShouldBe(["new", "y"]);
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenLineIsModifiedThroughRootWithFamilyIdAsAlternateKey()
    {
        // Arrange
        await Seed<FamilyAlternateKeyDbContext>(_otherFamilyId, context =>
            context.Roots.Add(ForeignFamilyAltRootWithLine())
        );
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        var line = AttachSpoofedFamilyAltRoot(context);
        line.Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        await using var otherScope = CreateScope(_otherFamilyId);
        var stored = await otherScope
            .ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>()
            .Roots.AsNoTracking()
            .SingleAsync();
        stored.Lines.Select(storedLine => storedLine.Text).ShouldBe(["x"]);
    }

    private AltKeyRoot SpoofedAlternateKeyRoot() =>
        new()
        {
            Id = _ownRootId,
            FamilyId = _callerFamilyId,
            Code = _foreignCode,
        };

    private AltKeyChild AttachSpoofedAlternateKeyRoot(AlternateKeyChildrenDbContext context)
    {
        var spoofed = SpoofedAlternateKeyRoot();
        var child = new AltKeyChild
        {
            Id = _childId,
            RootCode = _foreignCode,
            Text = "x",
        };
        spoofed.Children.Add(child);
        context.Roots.Attach(spoofed);
        return child;
    }

    private FamilyAltRoot ForeignFamilyAltRootWithLine()
    {
        var foreign = new FamilyAltRoot { Id = _foreignRootId, FamilyId = _otherFamilyId };
        foreign.Lines.Add(
            new FamilyAltLine
            {
                Id = _childId,
                RootId = _foreignRootId,
                Text = "x",
            }
        );
        return foreign;
    }

    private FamilyAltLine AttachSpoofedFamilyAltRoot(FamilyAlternateKeyDbContext context)
    {
        var spoofed = new FamilyAltRoot { Id = _foreignRootId, FamilyId = _callerFamilyId };
        var line = new FamilyAltLine
        {
            Id = _childId,
            RootId = _foreignRootId,
            Text = "x",
        };
        spoofed.Lines.Add(line);
        context.Roots.Attach(spoofed);
        return line;
    }

    private AltKeyChild OwnChild(string text) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            RootCode = _ownCode,
            Text = text,
        };

    private async Task SeedAlternateKeyRoots()
    {
        var foreign = new AltKeyRoot
        {
            Id = _foreignRootId,
            FamilyId = _otherFamilyId,
            Code = _foreignCode,
        };
        foreign.Children.Add(
            new AltKeyChild
            {
                Id = _childId,
                RootCode = _foreignCode,
                Text = "x",
            }
        );
        await Seed<AlternateKeyChildrenDbContext>(_otherFamilyId, context => context.Roots.Add(foreign));
        var own = new AltKeyRoot
        {
            Id = _ownRootId,
            FamilyId = _callerFamilyId,
            Code = _ownCode,
        };
        await Seed<AlternateKeyChildrenDbContext>(_callerFamilyId, context => context.Roots.Add(own));
    }

    private async Task SeedFamilyKeyRoot(Guid familyId, Guid lineId)
    {
        var root = new FamilyKeyRoot { FamilyId = familyId };
        root.Lines.Add(
            new FamilyKeyLine
            {
                Id = lineId,
                RootFamilyId = familyId,
                Text = "x",
            }
        );
        await Seed<FamilyKeyRootDbContext>(familyId, context => context.Roots.Add(root));
    }

    private async Task SeedKeyTokenRoot()
    {
        var root = new KeyTokenRoot { Id = _ownRootId, FamilyId = _callerFamilyId };
        var line = new KeyTokenLine
        {
            RootId = _ownRootId,
            Id = _childId,
            Text = "x",
        };
        line.Notes.Add(
            new KeyTokenNote
            {
                Id = Guid.CreateVersion7(),
                LineRootId = _ownRootId,
                LineId = _childId,
                Text = "x",
            }
        );
        root.Lines.Add(line);
        await Seed<KeyTokenLinesDbContext>(_callerFamilyId, context => context.Roots.Add(root));
    }

    private async Task SeedOwnChild()
    {
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<AlternateKeyChildrenDbContext>();
        var root = await context.Roots.SingleAsync();
        root.Children.Add(OwnChild("x"));
        await context.SaveChangesAsync();
    }

    private async Task<List<string>> StoredOwnChildTexts()
    {
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<AlternateKeyChildrenDbContext>();
        var root = await context.Roots.AsNoTracking().SingleAsync();
        return [.. root.Children.Select(child => child.Text)];
    }

    private async Task<List<Guid>> StoredOwnRootIds()
    {
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<AlternateKeyChildrenDbContext>();
        return await context.Roots.AsNoTracking().Select(root => root.Id).ToListAsync();
    }

    private async Task<List<string>> StoredForeignChildTexts()
    {
        await using var scope = CreateScope(_otherFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<AlternateKeyChildrenDbContext>();
        var root = await context.Roots.AsNoTracking().SingleAsync(root => root.Id == _foreignRootId);
        return [.. root.Children.Select(child => child.Text)];
    }

    private async Task<List<string>> StoredFamilyKeyLineTexts(Guid familyId)
    {
        await using var scope = CreateScope(familyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyKeyRootDbContext>();
        var root = await context.Roots.AsNoTracking().SingleAsync();
        return [.. root.Lines.Select(line => line.Text)];
    }

    private async Task<(string Line, string Note)> StoredKeyTokenTexts()
    {
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<KeyTokenLinesDbContext>();
        var root = await context.Roots.AsNoTracking().SingleAsync();
        var line = root.Lines.Single();
        return (line.Text, line.Notes.Single().Text);
    }

    private async Task Seed<TContext>(Guid familyId, Action<TContext> add)
        where TContext : ModuleDbContext
    {
        await using var scope = CreateScope(familyId);
        var context = scope.ServiceProvider.GetRequiredService<TContext>();
        add(context);
        await context.SaveChangesAsync();
    }

    // EnsureCreated does nothing when the database already has tables, so the schema is created from the script.
    private async Task CreateTables<TContext>()
        where TContext : ModuleDbContext
    {
        await using var scope = _services!.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TContext>().Database;
        await database.ExecuteSqlRawAsync(database.GenerateCreateScript());
    }

    private AsyncServiceScope CreateScope(params Guid[] familyIds)
    {
        var scope = _services!.CreateAsyncScope();
        scope
            .ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(new ParentCaller(Guid.NewGuid()), familyIds);
        return scope;
    }
}
