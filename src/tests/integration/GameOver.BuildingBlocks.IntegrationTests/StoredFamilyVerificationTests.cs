using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.BuildingBlocks.IntegrationTests.TestModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace GameOver.BuildingBlocks.IntegrationTests;

// A root whose FamilyId is a key that the ownership foreign key of its owned rows does not reference: EF cannot mark the
// key as modified, so the stored family of the root is verified with a locking query in the transaction of the save.
public sealed class StoredFamilyVerificationTests
{
    private static readonly TimeSpan _blocked = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);
    private readonly Guid _callerFamilyId = Guid.CreateVersion7();
    private readonly Guid _otherFamilyId = Guid.CreateVersion7();
    private readonly Guid _ownRootId = Guid.CreateVersion7();
    private readonly Guid _foreignRootId = Guid.CreateVersion7();
    private readonly Guid _ownLineId = Guid.CreateVersion7();
    private readonly Guid _foreignLineId = Guid.CreateVersion7();
    private readonly CommandProbe _probe = new();
    private FakeTimeProvider _time = new();
    private NpgsqlDataSource? _dataSource;
    private ServiceProvider? _services;

    [SetUp]
    public async Task SetUpServices()
    {
        _dataSource = NpgsqlDataSource.Create(PostgresFixture.ConnectionString);
        var services = new ServiceCollection();
        services.AddFakeLogging();
        services.AddSingleton(_dataSource);
        _time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero));
        services.AddSingleton<TimeProvider>(_time);
        services.AddBuildingBlocksInfrastructure();
        services.AddModuleDbContext<CompositeKeyRootDbContext>(CompositeKeyRootDbContext.Schema, "composite_key");
        services.AddModuleDbContext<AuditedRootsDbContext>(AuditedRootsDbContext.Schema, "audited_roots");
        services.AddModuleDbContext<FamilyAlternateKeyDbContext>(FamilyAlternateKeyDbContext.Schema, "family_alt_key");
        services.AddModuleDbContext<FamilyKeyRootDbContext>(FamilyKeyRootDbContext.Schema, "family_key");
        services.AddModuleDbContext<FamilyCodeRootDbContext>(FamilyCodeRootDbContext.Schema, "family_code");
        services.ConfigureDbContext<FamilyAlternateKeyDbContext>(options => options.AddInterceptors(_probe));
        services.ConfigureDbContext<FamilyKeyRootDbContext>(options => options.AddInterceptors(_probe));
        services.ConfigureDbContext<FamilyCodeRootDbContext>(options => options.AddInterceptors(_probe));
        _services = services.BuildServiceProvider();
        await RecreateSchema<FamilyAlternateKeyDbContext>(FamilyAlternateKeyDbContext.Schema);
        await RecreateSchema<FamilyKeyRootDbContext>(FamilyKeyRootDbContext.Schema);
        await RecreateSchema<FamilyCodeRootDbContext>(FamilyCodeRootDbContext.Schema);
        await RecreateSchema<CompositeKeyRootDbContext>(CompositeKeyRootDbContext.Schema);
        await RecreateSchema<AuditedRootsDbContext>(AuditedRootsDbContext.Schema);
    }

    [TearDown]
    public async Task TearDownServices()
    {
        _probe.Release();
        if (_dataSource is not null)
        {
            await DropSchema(CompositeKeyRootDbContext.Schema);
            await DropSchema(AuditedRootsDbContext.Schema);
        }

        if (_services is not null)
            await _services.DisposeAsync();
        if (_dataSource is not null)
            await _dataSource.DisposeAsync();
    }

    [Test]
    public async Task SaveChanges_Saves_WhenOwnLineIsModifiedThroughRootWithFamilyIdAsAlternateKey()
    {
        // Arrange
        await SeedAltRoot(_ownRootId, _callerFamilyId, _ownLineId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        var root = await context.Roots.SingleAsync();
        root.Lines.Single().Text = "y";

        // Act
        await context.SaveChangesAsync();

        // Assert
        var storedAltLineText = await StoredAltLineText(_ownLineId);
        storedAltLineText.ShouldBe("y");
    }

    [Test]
    public async Task SaveChanges_Saves_WhenOwnLineIsModifiedThroughRootWithFamilyIdAsAlternateKeyOnSynchronousSave()
    {
        // Arrange
        await SeedAltRoot(_ownRootId, _callerFamilyId, _ownLineId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        context.Roots.Single().Lines.Single().Text = "y";

        // Act
        context.SaveChanges();

        // Assert
        var storedAltLineText = await StoredAltLineText(_ownLineId);
        storedAltLineText.ShouldBe("y");
    }

    [Test]
    public async Task SaveChanges_Saves_WhenLinesAreAddedAndRemovedThroughRootWithFamilyIdAsAlternateKey()
    {
        // Arrange
        await SeedAltRoot(_ownRootId, _callerFamilyId, _ownLineId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        var root = await context.Roots.SingleAsync();
        root.Lines.Clear();
        root.Lines.Add(AltLine(_foreignLineId, _ownRootId, "new"));

        // Act
        await context.SaveChangesAsync();

        // Assert
        var foreignLineText = await StoredAltLineText(_foreignLineId);
        foreignLineText.ShouldBe("new");
        var ownLineText = await StoredAltLineText(_ownLineId);
        ownLineText.ShouldBeNull();
    }

    [Test]
    public async Task SaveChanges_Saves_WhenLineMovesBetweenRootsOfCallerFamilies()
    {
        // Arrange
        var secondRootId = Guid.CreateVersion7();
        await SeedAltRoot(_ownRootId, _callerFamilyId, _ownLineId);
        await SeedAltRoot(secondRootId, _otherFamilyId, Guid.CreateVersion7());
        await using var scope = CreateScope(_callerFamilyId, _otherFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        var roots = await context.Roots.ToListAsync();
        var line = roots.Single(root => root.Id == _ownRootId).Lines.Single();
        roots.Single(root => root.Id == _ownRootId).Lines.Remove(line);
        roots.Single(root => root.Id == secondRootId).Lines.Add(AltLine(_ownLineId, secondRootId, "moved"));

        // Act
        await context.SaveChangesAsync();

        // Assert
        var storedAltLineText = await StoredAltLineText(_ownLineId);
        storedAltLineText.ShouldBe("moved");
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenForeignLineIsModifiedThroughRootClaimingCallerFamily()
    {
        // Arrange
        await SeedForeignAltRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        ClaimForeignRoot(context).Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        var storedAltLineText = await StoredAltLineText(_foreignLineId);
        storedAltLineText.ShouldBe("x");
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenForeignLineIsModifiedThroughRootClaimingCallerFamilyOnSynchronousSave()
    {
        // Arrange
        await SeedForeignAltRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        ClaimForeignRoot(context).Text = "y";

        // Act
        Action save = () => context.SaveChanges();

        // Assert
        save.ShouldThrow<DbUpdateConcurrencyException>();
        var storedAltLineText = await StoredAltLineText(_foreignLineId);
        storedAltLineText.ShouldBe("x");
        context.Database.CurrentTransaction.ShouldBeNull();
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenForeignLineIsRemovedThroughRootClaimingCallerFamily()
    {
        // Arrange
        await SeedForeignAltRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        var line = ClaimForeignRoot(context);
        context.Entry(line).State = EntityState.Deleted;

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        var storedAltLineText = await StoredAltLineText(_foreignLineId);
        storedAltLineText.ShouldBe("x");
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenLineIsAddedToForeignRootThroughRootClaimingCallerFamily()
    {
        // Arrange
        await SeedForeignAltRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        var claimed = new FamilyAltRoot { Id = _foreignRootId, FamilyId = _callerFamilyId };
        context.Roots.Attach(claimed);
        claimed.Lines.Add(AltLine(Guid.CreateVersion7(), _foreignRootId, "new"));
        context.ChangeTracker.DetectChanges();

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        var storedAltLineCount = await StoredAltLineCount(_foreignRootId);
        storedAltLineCount.ShouldBe(1);
    }

    [Test]
    public async Task SaveChanges_RollsBackEverything_WhenStoredFamilyDiffersAndNewOwnRootIsSaved()
    {
        // Arrange
        await SeedForeignAltRoot();
        var newFamilyId = Guid.CreateVersion7();
        await using var scope = CreateScope(_callerFamilyId, newFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        ClaimForeignRoot(context).Text = "y";
        var newRootId = Guid.CreateVersion7();
        context.Roots.Add(new FamilyAltRoot { Id = newRootId, FamilyId = newFamilyId });

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        var storedAltLineText = await StoredAltLineText(_foreignLineId);
        storedAltLineText.ShouldBe("x");
        var storedAltRootCount = await StoredAltRootCount(newRootId);
        storedAltRootCount.ShouldBe(0);
    }

    [Test]
    public async Task SaveChanges_ThrowsBeforeAnyCommand_WhenForeignLineIsModifiedThroughRootOfOtherFamily()
    {
        // Arrange
        await SeedForeignAltRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        var root = new FamilyAltRoot { Id = _foreignRootId, FamilyId = _otherFamilyId };
        var line = AltLine(_foreignLineId, _foreignRootId, "x");
        root.Lines.Add(line);
        context.Roots.Attach(root);
        line.Text = "y";
        var commands = _probe.Commands.Count;

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
        _probe.Commands.Count.ShouldBe(commands);
        var storedAltLineText = await StoredAltLineText(_foreignLineId);
        storedAltLineText.ShouldBe("x");
    }

    [Test]
    public async Task SaveChanges_ThrowsBeforeAnyCommand_WhenForeignLineIsModifiedThroughRootWithFamilyIdAsPrimaryKeyOfOtherFamily()
    {
        // Arrange
        await SeedFamilyKeyRoot(_otherFamilyId, _foreignLineId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyKeyRootDbContext>();
        var root = new FamilyKeyRoot { FamilyId = _otherFamilyId };
        var line = new FamilyKeyLine
        {
            Id = _foreignLineId,
            RootFamilyId = _otherFamilyId,
            Text = "x",
        };
        root.Lines.Add(line);
        context.Roots.Attach(root);
        line.Text = "y";
        var commands = _probe.Commands.Count;

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<InvalidOperationException>(save);
        _probe.Commands.Count.ShouldBe(commands);
        var storedText = await StoredText(FamilyKeyRootDbContext.Schema, _foreignLineId);
        storedText.ShouldBe("x");
    }

    [Test]
    public async Task SaveChanges_Saves_WhenOwnLineIsModifiedThroughRootWithFamilyIdAsPrimaryKeyAndAlternateKeyReference()
    {
        // Arrange
        var code = Guid.CreateVersion7();
        await SeedCodeRoot(_callerFamilyId, code, _ownLineId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyCodeRootDbContext>();
        var root = await context.Roots.SingleAsync();
        root.Lines.Single().Text = "y";

        // Act
        await context.SaveChangesAsync();

        // Assert
        var storedText = await StoredText(FamilyCodeRootDbContext.Schema, _ownLineId);
        storedText.ShouldBe("y");
        context.Roots.Local.Single().Lines.Single().Text.ShouldBe("y");
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenForeignLineIsModifiedThroughRootWithFamilyIdAsPrimaryKeyClaimingForeignCode()
    {
        // Arrange
        var foreignCode = Guid.CreateVersion7();
        await SeedCodeRoot(_otherFamilyId, foreignCode, _foreignLineId);
        await SeedCodeRoot(_callerFamilyId, Guid.CreateVersion7(), _ownLineId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyCodeRootDbContext>();
        var claimed = new FamilyCodeRoot { FamilyId = _callerFamilyId, Code = foreignCode };
        var line = new FamilyCodeLine
        {
            Id = _foreignLineId,
            RootCode = foreignCode,
            Text = "x",
        };
        claimed.Lines.Add(line);
        context.Roots.Attach(claimed);
        line.Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        var storedText = await StoredText(FamilyCodeRootDbContext.Schema, _foreignLineId);
        storedText.ShouldBe("x");
    }

    [Test]
    public async Task SaveChanges_DoesNotCommitExternalTransaction_WhenOwnLineIsModified()
    {
        // Arrange
        await SeedAltRoot(_ownRootId, _callerFamilyId, _ownLineId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync();
        var root = await context.Roots.SingleAsync();
        root.Lines.Single().Text = "y";

        // Act
        await context.SaveChangesAsync();

        // Assert
        context.Database.CurrentTransaction.ShouldBeSameAs(transaction);
        var storedAltLineTextBeforeRollback = await StoredAltLineText(_ownLineId);
        storedAltLineTextBeforeRollback.ShouldBe("x");
        await transaction.RollbackAsync();
        var storedAltLineTextAfterRollback = await StoredAltLineText(_ownLineId);
        storedAltLineTextAfterRollback.ShouldBe("x");
    }

    [Test]
    public async Task SaveChanges_KeepsExternalTransactionUsable_WhenOwnLineIsModified()
    {
        // Arrange
        await SeedAltRoot(_ownRootId, _callerFamilyId, _ownLineId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync();
        var root = await context.Roots.SingleAsync();
        root.Lines.Single().Text = "y";
        await context.SaveChangesAsync();

        // Act
        await transaction.CommitAsync();

        // Assert
        var storedAltLineText = await StoredAltLineText(_ownLineId);
        storedAltLineText.ShouldBe("y");
    }

    [Test]
    public async Task SaveChanges_KeepsExternalTransactionUsable_WhenStoredFamilyDiffers()
    {
        // Arrange
        await SeedForeignAltRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync();
        ClaimForeignRoot(context).Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        context.Database.CurrentTransaction.ShouldBeSameAs(transaction);
        await transaction.CommitAsync();
        var storedAltLineText = await StoredAltLineText(_foreignLineId);
        storedAltLineText.ShouldBe("x");
    }

    [Test]
    public async Task SaveChanges_LeavesNoTransaction_WhenSaveSucceeds()
    {
        // Arrange
        await SeedAltRoot(_ownRootId, _callerFamilyId, _ownLineId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        var root = await context.Roots.SingleAsync();
        root.Lines.Single().Text = "y";

        // Act
        await context.SaveChangesAsync();

        // Assert
        context.Database.CurrentTransaction.ShouldBeNull();
        await ShouldReleaseRootLock(_ownRootId);
    }

    [Test]
    public async Task SaveChanges_LeavesNoTransaction_WhenStoredFamilyDiffers()
    {
        // Arrange
        await SeedForeignAltRoot();
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        ClaimForeignRoot(context).Text = "y";

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        context.Database.CurrentTransaction.ShouldBeNull();
        await ShouldReleaseRootLock(_foreignRootId);
    }

    [Test]
    public async Task SaveChanges_RollsBackAndLeavesNoTransaction_WhenWriteFailsAfterVerification()
    {
        // Arrange
        await SeedAltRoot(_ownRootId, _callerFamilyId, _ownLineId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        var root = await context.Roots.SingleAsync();
        root.Lines.Single().Text = "y";
        await Execute($"DELETE FROM {FamilyAlternateKeyDbContext.Schema}.lines WHERE id = @id", _ownLineId);

        // Act
        var save = context.SaveChangesAsync();

        // Assert
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save);
        context.Database.CurrentTransaction.ShouldBeNull();
        await ShouldReleaseRootLock(_ownRootId);
    }

    [Test]
    public async Task SaveChanges_ThrowsAndLeavesNoTransaction_WhenCancelled()
    {
        // Arrange
        await SeedAltRoot(_ownRootId, _callerFamilyId, _ownLineId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        var root = await context.Roots.SingleAsync();
        root.Lines.Single().Text = "y";
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        var save = context.SaveChangesAsync(cancellation.Token);

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(save);
        context.Database.CurrentTransaction.ShouldBeNull();
        var storedAltLineText = await StoredAltLineText(_ownLineId);
        storedAltLineText.ShouldBe("x");
        await ShouldReleaseRootLock(_ownRootId);
    }

    [Test]
    public async Task SaveChanges_BlocksFamilyReassignmentUntilCommit_WhenOwnLineIsModified()
    {
        // Arrange
        await SeedAltRoot(_ownRootId, _callerFamilyId, _ownLineId);
        _probe.HoldWhen(text => text.Contains("UPDATE", StringComparison.Ordinal) && text.Contains(".lines"));
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        var root = await context.Roots.SingleAsync();
        root.Lines.Single().Text = "y";
        var save = context.SaveChangesAsync();
        await ReachedHeldWrite(save);

        // Act
        var reassignment = ReassignRoot(_ownRootId, Guid.CreateVersion7());
        var finishedWhileSaving = await Finishes(reassignment);
        _probe.Release();
        await save.WaitAsync(_patience);
        await reassignment.WaitAsync(_patience);

        // Assert
        finishedWhileSaving.ShouldBeFalse();
        var storedAltLineText = await StoredAltLineText(_ownLineId);
        storedAltLineText.ShouldBe("y");
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenFamilyIsReassignedBeforeVerification()
    {
        // Arrange
        await SeedAltRoot(_ownRootId, _callerFamilyId, _ownLineId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        var root = await context.Roots.SingleAsync();
        root.Lines.Single().Text = "y";
        await using var connection = await _dataSource!.OpenConnectionAsync();
        await using var reassignment = await connection.BeginTransactionAsync();
        await UpdateFamilyIdOfRoot(connection, reassignment, _ownRootId);

        // Act
        var save = context.SaveChangesAsync();
        var finishedWhileLocked = await Finishes(save);
        await reassignment.CommitAsync();

        // Assert
        finishedWhileLocked.ShouldBeFalse();
        await Should.ThrowAsync<DbUpdateConcurrencyException>(save.WaitAsync(_patience));
        var storedAltLineText = await StoredAltLineText(_ownLineId);
        storedAltLineText.ShouldBe("x");
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenForeignRootKeyCollidesWithOwnRootKeyAfterJoining()
    {
        // Arrange
        await SeedCompositeRoot("a|b", "c", _callerFamilyId, _ownLineId);
        await SeedCompositeRoot("a", "b|c", _otherFamilyId, _foreignLineId);
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<CompositeKeyRootDbContext>();
        var ownRoot = await context.Roots.SingleAsync();
        ownRoot.Lines.Single().Text = "y";
        var foreignLine = ClaimForeignCompositeRoot(context, _foreignLineId);
        foreignLine.Text = "y";

        // Act
        var failure = await Attempt(context.SaveChangesAsync());

        // Assert
        context.Roots.Local.Single(root => root.Part1 == "a|b").Lines.Single().Text.ShouldBe("y");
        var foreignText = await StoredText(CompositeKeyRootDbContext.Schema, _foreignLineId);
        var ownText = await StoredText(CompositeKeyRootDbContext.Schema, _ownLineId);
        failure.ShouldSatisfyAllConditions(
            () => failure.ShouldBeOfType<DbUpdateConcurrencyException>(),
            () => foreignText.ShouldBe("x"),
            () => ownText.ShouldBe("x")
        );
    }

    [Test]
    public async Task SaveChanges_ThrowsConcurrencyException_WhenSavingChangesCallbackClaimsForeignRootAfterValidation()
    {
        // Arrange
        await SeedForeignAltRoot();
        var newFamilyId = Guid.CreateVersion7();
        await using var scope = CreateScope(_callerFamilyId, newFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        context.Roots.Add(new FamilyAltRoot { Id = Guid.CreateVersion7(), FamilyId = newFamilyId });
        context.SavingChanges += (_, _) =>
        {
            ClaimForeignRoot(context).Text = "y";
            context.ChangeTracker.DetectChanges();
        };

        // Act
        var failure = await Attempt(context.SaveChangesAsync());

        // Assert
        var foreignText = await StoredAltLineText(_foreignLineId);
        failure.ShouldSatisfyAllConditions(
            () => failure.ShouldBeOfType<DbUpdateConcurrencyException>(),
            () => foreignText.ShouldBe("x")
        );
    }

    [Test]
    public async Task SaveChanges_ThrowsInvalidOperationException_WhenSavingChangesCallbackModifiesLineOfOtherFamilyRoot()
    {
        // Arrange
        await SeedForeignAltRoot();
        var newFamilyId = Guid.CreateVersion7();
        await using var scope = CreateScope(_callerFamilyId, newFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        context.Roots.Add(new FamilyAltRoot { Id = Guid.CreateVersion7(), FamilyId = newFamilyId });
        context.SavingChanges += (_, _) =>
        {
            var root = new FamilyAltRoot { Id = _foreignRootId, FamilyId = _otherFamilyId };
            var line = AltLine(_foreignLineId, _foreignRootId, "x");
            root.Lines.Add(line);
            context.Roots.Attach(root);
            line.Text = "y";
            context.ChangeTracker.DetectChanges();
        };

        // Act
        var failure = await Attempt(context.SaveChangesAsync());

        // Assert
        var foreignText = await StoredAltLineText(_foreignLineId);
        failure.ShouldSatisfyAllConditions(
            () => failure.ShouldBeOfType<InvalidOperationException>(),
            () => foreignText.ShouldBe("x")
        );
    }

    [Test]
    public async Task SaveChanges_KeepsExternalTransactionUsable_WhenVerificationIsCancelledWhileWaitingForLock()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource(_blocked);

        // Act
        var outcome = await SaveWhileRootLockIsHeld(
            _ => Task.CompletedTask,
            context => context.SaveChangesAsync(cancellation.Token)
        );

        // Assert
        outcome.ShouldSatisfyAllConditions(
            () => outcome.SaveFailure.ShouldBeAssignableTo<OperationCanceledException>(),
            () => outcome.FollowUpFailure.ShouldBeNull(),
            () => outcome.CommitFailure.ShouldBeNull(),
            () => outcome.EarlierRootCount.ShouldBe(1)
        );
    }

    [Test]
    public async Task SaveChanges_KeepsExternalTransactionUsable_WhenVerificationFailsWhileWaitingForLock()
    {
        // Act
        var outcome = await SaveWhileRootLockIsHeld(
            context => context.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '500ms'"),
            context => context.SaveChangesAsync()
        );

        // Assert
        outcome.ShouldSatisfyAllConditions(
            () => outcome.SaveFailure.ShouldNotBeNull(),
            () => outcome.FollowUpFailure.ShouldBeNull(),
            () => outcome.CommitFailure.ShouldBeNull(),
            () => outcome.EarlierRootCount.ShouldBe(1)
        );
    }

    [Test]
    public async Task SaveChanges_ReportsUpdatedAtOfRoot_WhenOnlyLineOfRootWithPlainFamilyIdChanges()
    {
        // Arrange
        var rootId = Guid.CreateVersion7();
        var created = _time.GetUtcNow();
        var root = new AuditedRoot { Id = rootId, FamilyId = _callerFamilyId };
        root.Lines.Add(new AuditedLine { Id = _ownLineId, Text = "x" });
        await Seed<AuditedRootsDbContext>(_callerFamilyId, context => context.Roots.Add(root));
        _time.Advance(TimeSpan.FromHours(1));
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<AuditedRootsDbContext>();
        var storedRoot = await context.Roots.SingleAsync();
        storedRoot.Lines.Single().Text = "y";

        // Act
        await context.SaveChangesAsync();

        // Assert
        var updated = await StoredUpdatedAt("roots", rootId);
        TestContext.Out.WriteLine(
            $"plain FamilyId: created {created:O}, saved {_time.GetUtcNow():O}, stored {updated:O}"
        );
        context.Roots.Local.Single().Lines.Single().Text.ShouldBe("y");
        var storedText = await StoredText(AuditedRootsDbContext.Schema, "root_lines", _ownLineId);
        storedText.ShouldBe("y");
    }

    [Test]
    public async Task SaveChanges_ReportsUpdatedAtOfRoot_WhenOnlyLineOfRootWithFamilyIdAsAlternateKeyChanges()
    {
        // Arrange
        var rootId = Guid.CreateVersion7();
        var created = _time.GetUtcNow();
        var root = new AuditedKeyRoot { Id = rootId, FamilyId = _callerFamilyId };
        root.Lines.Add(new AuditedLine { Id = _ownLineId, Text = "x" });
        await Seed<AuditedRootsDbContext>(_callerFamilyId, context => context.KeyRoots.Add(root));
        _time.Advance(TimeSpan.FromHours(1));
        await using var scope = CreateScope(_callerFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<AuditedRootsDbContext>();
        var keyRoot = await context.KeyRoots.SingleAsync();
        keyRoot.Lines.Single().Text = "y";

        // Act
        await context.SaveChangesAsync();

        // Assert
        var updated = await StoredUpdatedAt("key_roots", rootId);
        TestContext.Out.WriteLine(
            $"key FamilyId: created {created:O}, saved {_time.GetUtcNow():O}, stored {updated:O}"
        );
        var storedText = await StoredText(AuditedRootsDbContext.Schema, "key_root_lines", _ownLineId);
        storedText.ShouldBe("y");
    }

    private static async Task<Exception?> Attempt(Task task)
    {
        try
        {
            await task;
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    // An external transaction saves a new root, then a verification waits for a root lock that another connection holds.
    private async Task<LockWaitOutcome> SaveWhileRootLockIsHeld(
        Func<FamilyAlternateKeyDbContext, Task> prepare,
        Func<FamilyAlternateKeyDbContext, Task> save
    )
    {
        await SeedAltRoot(_ownRootId, _callerFamilyId, _ownLineId);
        await using var scope = CreateScope(_callerFamilyId, _otherFamilyId);
        var context = scope.ServiceProvider.GetRequiredService<FamilyAlternateKeyDbContext>();
        var earlierRootId = Guid.CreateVersion7();
        await using var transaction = await BeginSaveWithEarlierRoot(context, earlierRootId);
        await prepare(context);
        await using var connection = await _dataSource!.OpenConnectionAsync();
        await using var holder = await connection.BeginTransactionAsync();
        await UpdateFamilyIdOfRoot(connection, holder, _ownRootId);

        var saveFailure = await Attempt(save(context));
        var followUpFailure = await Attempt(context.Database.ExecuteSqlRawAsync("SELECT 1"));
        await holder.RollbackAsync();
        var commitFailure = await Attempt(transaction.CommitAsync());
        return new LockWaitOutcome(
            saveFailure,
            followUpFailure,
            commitFailure,
            await StoredAltRootCount(earlierRootId)
        );
    }

    private async Task<IDbContextTransaction> BeginSaveWithEarlierRoot(
        FamilyAlternateKeyDbContext context,
        Guid earlierRootId
    )
    {
        var transaction = await context.Database.BeginTransactionAsync();
        context.Roots.Add(new FamilyAltRoot { Id = earlierRootId, FamilyId = _otherFamilyId });
        await context.SaveChangesAsync();
        var ownRoot = await context.Roots.SingleAsync(root => root.Id == _ownRootId);
        ownRoot.Lines.Single().Text = "y";
        return transaction;
    }

    // The reassignment itself never commits here; the caller holds the transaction open to keep the row locked.
    private static async Task UpdateFamilyIdOfRoot(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid rootId
    )
    {
        await using var update = new NpgsqlCommand(
            $"UPDATE {FamilyAlternateKeyDbContext.Schema}.roots SET family_id = @family WHERE id = @id",
            connection,
            transaction
        );
        update.Parameters.AddWithValue("family", Guid.CreateVersion7());
        update.Parameters.AddWithValue("id", rootId);
        await update.ExecuteNonQueryAsync();
    }

    private static FamilyAltLine AltLine(Guid id, Guid rootId, string text) =>
        new()
        {
            Id = id,
            RootId = rootId,
            Text = text,
        };

    private static async Task<bool> Finishes(Task task)
    {
        try
        {
            await task.WaitAsync(_blocked);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    private async Task ReachedHeldWrite(Task save)
    {
        var first = await Task.WhenAny(_probe.Reached, save).WaitAsync(_patience);
        if (first == save)
            await save;
    }

    private FamilyAltLine ClaimForeignRoot(FamilyAlternateKeyDbContext context)
    {
        var claimed = new FamilyAltRoot { Id = _foreignRootId, FamilyId = _callerFamilyId };
        var line = AltLine(_foreignLineId, _foreignRootId, "x");
        claimed.Lines.Add(line);
        context.Roots.Attach(claimed);
        return line;
    }

    // The claimed root has the key of the own root ("a|b") joined with the key of the foreign root ("b|c"): "a","b|c".
    private CompositeKeyLine ClaimForeignCompositeRoot(CompositeKeyRootDbContext context, Guid lineId)
    {
        var claimed = new CompositeKeyRoot
        {
            Part1 = "a",
            Part2 = "b|c",
            FamilyId = _callerFamilyId,
        };
        var line = new CompositeKeyLine
        {
            Id = lineId,
            RootPart1 = "a",
            RootPart2 = "b|c",
            Text = "x",
        };
        claimed.Lines.Add(line);
        context.Roots.Attach(claimed);
        return line;
    }

    private Task SeedForeignAltRoot() => SeedAltRoot(_foreignRootId, _otherFamilyId, _foreignLineId);

    private async Task SeedAltRoot(Guid rootId, Guid familyId, Guid lineId)
    {
        var root = new FamilyAltRoot { Id = rootId, FamilyId = familyId };
        root.Lines.Add(AltLine(lineId, rootId, "x"));
        await Seed<FamilyAlternateKeyDbContext>(familyId, context => context.Roots.Add(root));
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

    private async Task SeedCodeRoot(Guid familyId, Guid code, Guid lineId)
    {
        var root = new FamilyCodeRoot { FamilyId = familyId, Code = code };
        root.Lines.Add(
            new FamilyCodeLine
            {
                Id = lineId,
                RootCode = code,
                Text = "x",
            }
        );
        await Seed<FamilyCodeRootDbContext>(familyId, context => context.Roots.Add(root));
    }

    private Task<string?> StoredAltLineText(Guid lineId) => StoredText(FamilyAlternateKeyDbContext.Schema, lineId);

    private Task<string?> StoredText(string schema, Guid lineId) => StoredText(schema, "lines", lineId);

    private async Task<string?> StoredText(string schema, string table, Guid lineId)
    {
        await using var command = _dataSource!.CreateCommand($"SELECT text FROM {schema}.{table} WHERE id = @id");
        command.Parameters.AddWithValue("id", lineId);
        return await command.ExecuteScalarAsync() as string;
    }

    private async Task<object?> StoredUpdatedAt(string table, Guid rootId)
    {
        await using var command = _dataSource!.CreateCommand(
            $"SELECT updated_at FROM {AuditedRootsDbContext.Schema}.{table} WHERE id = @id"
        );
        command.Parameters.AddWithValue("id", rootId);
        return await command.ExecuteScalarAsync();
    }

    private async Task SeedCompositeRoot(string part1, string part2, Guid familyId, Guid lineId)
    {
        var root = new CompositeKeyRoot
        {
            Part1 = part1,
            Part2 = part2,
            FamilyId = familyId,
        };
        root.Lines.Add(
            new CompositeKeyLine
            {
                Id = lineId,
                RootPart1 = part1,
                RootPart2 = part2,
                Text = "x",
            }
        );
        await Seed<CompositeKeyRootDbContext>(familyId, context => context.Roots.Add(root));
    }

    private async Task DropSchema(string schema)
    {
        await using var drop = _dataSource!.CreateCommand($"DROP SCHEMA IF EXISTS {schema} CASCADE");
        await drop.ExecuteNonQueryAsync();
    }

    private async Task<long> StoredAltLineCount(Guid rootId)
    {
        await using var command = _dataSource!.CreateCommand(
            $"SELECT count(*) FROM {FamilyAlternateKeyDbContext.Schema}.lines WHERE root_id = @id"
        );
        command.Parameters.AddWithValue("id", rootId);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> StoredAltRootCount(Guid rootId)
    {
        await using var command = _dataSource!.CreateCommand(
            $"SELECT count(*) FROM {FamilyAlternateKeyDbContext.Schema}.roots WHERE id = @id"
        );
        command.Parameters.AddWithValue("id", rootId);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private Task ReassignRoot(Guid rootId, Guid familyId)
    {
        return Execute(
            $"UPDATE {FamilyAlternateKeyDbContext.Schema}.roots SET family_id = '{familyId}' WHERE id = @id",
            rootId
        );
    }

    // A lock that the save left behind would block this update.
    private async Task ShouldReleaseRootLock(Guid rootId) =>
        await ReassignRoot(rootId, Guid.CreateVersion7()).WaitAsync(TimeSpan.FromSeconds(5));

    private async Task Execute(string sql, Guid id)
    {
        await using var command = _dataSource!.CreateCommand(sql);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync();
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
    private async Task RecreateSchema<TContext>(string schema)
        where TContext : ModuleDbContext
    {
        await using var scope = _services!.CreateAsyncScope();
        await using var drop = _dataSource!.CreateCommand($"DROP SCHEMA IF EXISTS {schema} CASCADE");
        await drop.ExecuteNonQueryAsync();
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

    private sealed record LockWaitOutcome(
        Exception? SaveFailure,
        Exception? FollowUpFailure,
        Exception? CommitFailure,
        long EarlierRootCount
    );
}
