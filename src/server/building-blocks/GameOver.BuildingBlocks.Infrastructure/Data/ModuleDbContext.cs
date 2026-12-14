using GameOver.BuildingBlocks.Application.Callers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

// The family-scope query filter reads FamilyScopeIds. EF Core caches one model per context type and parameterizes only
// members of the context instance, so the filter must go through this member to see the caller of each request.
public abstract class ModuleDbContext : DbContext
{
    private static readonly IReadOnlySet<string> _noChecks = new HashSet<string>();

    private readonly ICallerContext _callerContext;

    protected ModuleDbContext(DbContextOptions options, ICallerContext callerContext)
        : base(options)
    {
        ArgumentNullException.ThrowIfNull(callerContext);
        _callerContext = callerContext;
    }

    internal IReadOnlyList<Guid> FamilyScopeIds => _callerContext.FamilyIds;

    // The write guard lets only a parent create a family, so it needs the kind of caller next to its families.
    internal Caller FamilyScopeCaller => _callerContext.Caller;

    // The stored-family checks of the running save, so the write guard can refuse a root that a SavingChanges handler
    // added after they ran.
    internal IReadOnlySet<string> VerifiedStoredFamilies { get; private set; } = _noChecks;

    // A save that needs the stored family of a root verified (StoredFamilyVerification) runs the verification and the
    // write in one transaction. An existing transaction is used and left to its owner; otherwise this save begins one,
    // commits it after the write, and rolls it back on any failure, so the lock of the verification covers the write.
    // The guard validates first, so a refused write sends no command.
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var roots = ValidateWrites();
        if (roots.Count == 0)
            return SaveVerified(acceptAllChangesOnSuccess, _noChecks);

        using var ownTransaction = Database.CurrentTransaction is null ? Database.BeginTransaction() : null;
        var verified = StoredFamilyVerification.Verify(this, roots, useSavepoint: ownTransaction is null);
        var acceptNow = ownTransaction is null && acceptAllChangesOnSuccess;
        var saved = SaveVerified(acceptNow, verified);
        ownTransaction?.Commit();
        AcceptChanges(ownTransaction is not null && acceptAllChangesOnSuccess);
        return saved;
    }

    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default
    )
    {
        var roots = ValidateWrites();
        if (roots.Count == 0)
            return await SaveVerifiedAsync(acceptAllChangesOnSuccess, _noChecks, cancellationToken);

        await using var ownTransaction = Database.CurrentTransaction is null
            ? await Database.BeginTransactionAsync(cancellationToken)
            : null;
        return await SaveWithOwnTransactionAsync(roots, ownTransaction, acceptAllChangesOnSuccess, cancellationToken);
    }

    private async Task<int> SaveWithOwnTransactionAsync(
        IReadOnlyList<KeyFamilyRoot> roots,
        IDbContextTransaction? ownTransaction,
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken
    )
    {
        var verified = await StoredFamilyVerification.Verify(
            this,
            roots,
            useSavepoint: ownTransaction is null,
            cancellationToken
        );
        var acceptNow = ownTransaction is null && acceptAllChangesOnSuccess;
        var saved = await SaveVerifiedAsync(acceptNow, verified, cancellationToken);
        await CommitAsync(ownTransaction, cancellationToken);
        AcceptChanges(ownTransaction is not null && acceptAllChangesOnSuccess);
        return saved;
    }

    private int SaveVerified(bool acceptAllChanges, IReadOnlySet<string> verified)
    {
        VerifiedStoredFamilies = verified;
        try
        {
            return base.SaveChanges(acceptAllChanges);
        }
        finally
        {
            VerifiedStoredFamilies = _noChecks;
        }
    }

    private async Task<int> SaveVerifiedAsync(
        bool acceptAllChanges,
        IReadOnlySet<string> verified,
        CancellationToken cancellationToken
    )
    {
        VerifiedStoredFamilies = verified;
        try
        {
            return await base.SaveChangesAsync(acceptAllChanges, cancellationToken);
        }
        finally
        {
            VerifiedStoredFamilies = _noChecks;
        }
    }

    private static Task CommitAsync(IDbContextTransaction? transaction, CancellationToken cancellationToken) =>
        transaction?.CommitAsync(cancellationToken) ?? Task.CompletedTask;

    private IReadOnlyList<KeyFamilyRoot> ValidateWrites()
    {
        if (ChangeTracker.AutoDetectChangesEnabled)
            ChangeTracker.DetectChanges();
        return FamilyWriteGuard.Validate(this);
    }

    // The tracker accepts its changes only after the commit, as EF does when it owns the transaction.
    private void AcceptChanges(bool acceptAllChangesOnSuccess)
    {
        if (acceptAllChangesOnSuccess)
            ChangeTracker.AcceptAllChanges();
    }
}
