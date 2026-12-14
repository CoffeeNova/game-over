using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

// The write-side counterpart of the family-scope query filter: a save fails closed when it touches a family-owned row
// of a family outside the caller's families (ADR-0014).
internal sealed class FamilyWriteGuard : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Guard(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Guard(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void Guard(DbContext? context)
    {
        if (context is not ModuleDbContext moduleContext)
            throw NotModuleContext(context);

        var roots = Validate(moduleContext);
        StoredFamilyVerification.EnsureVerified(moduleContext, roots, moduleContext.VerifiedStoredFamilies);
    }

    // Returns the tracked roots whose stored family the save must still verify in the database.
    internal static IReadOnlyList<KeyFamilyRoot> Validate(ModuleDbContext context)
    {
        var keyRoots = OwnedEntityRoots.MarkOwnershipChainsModified(context.ChangeTracker);
        var entries = context.ChangeTracker.Entries<IFamilyOwned>().ToList();
        var allowed = AllowedFamilyIds(context, entries);
        foreach (var entry in entries)
        {
            if (!IsAllowed(entry, allowed))
                throw ForeignFamilyWrite(entry.Metadata.ClrType);
        }

        if (keyRoots.FirstOrDefault(root => !allowed.Contains(root.FamilyId)) is { } foreign)
            throw ForeignFamilyWrite(foreign.ClrType);

        return [.. keyRoots.Where(root => root.NeedsStoredCheck)];
    }

    // Every added root must name its own family. Only a parent may create a family: for any other caller an added root
    // extends nothing and is checked like any other row.
    private static HashSet<Guid> AllowedFamilyIds(ModuleDbContext context, List<EntityEntry<IFamilyOwned>> entries)
    {
        HashSet<Guid> allowed = [.. context.FamilyScopeIds];
        List<Guid> newFamilyIds =
        [
            .. entries.Where(entry => entry is { State: EntityState.Added, Entity: IFamilyRoot }).Select(NewFamilyId),
        ];
        if (context.FamilyScopeCaller is ParentCaller)
            allowed.UnionWith(newFamilyIds);
        return allowed;
    }

    // A new root creates exactly one family: the one named by its own ID, so it cannot claim the ID of an existing one.
    private static Guid NewFamilyId(EntityEntry<IFamilyOwned> entry)
    {
        var familyId = entry.Property<Guid>(nameof(IFamilyOwned.FamilyId)).CurrentValue;
        if (!IsPrimaryKey(entry, familyId))
            throw NewRootFamilyIdMismatch(entry.Metadata.ClrType);
        return familyId;
    }

    private static bool IsPrimaryKey(EntityEntry<IFamilyOwned> entry, Guid value) =>
        entry.Metadata.FindPrimaryKey()?.Properties is [{ } idProperty]
        && entry.Property(idProperty.Name).CurrentValue is Guid id
        && id == value;

    private static bool IsAllowed(EntityEntry<IFamilyOwned> entry, HashSet<Guid> allowed)
    {
        var familyId = entry.Property<Guid>(nameof(IFamilyOwned.FamilyId));
        return entry.State switch
        {
            EntityState.Added => allowed.Contains(familyId.CurrentValue),
            EntityState.Modified or EntityState.Deleted => allowed.Contains(familyId.OriginalValue)
                && allowed.Contains(familyId.CurrentValue),
            _ => true,
        };
    }

    private static InvalidOperationException NotModuleContext(DbContext? context) =>
        new($"{context?.GetType().Name ?? "The context"} must derive from {nameof(ModuleDbContext)}.");

    private static InvalidOperationException ForeignFamilyWrite(Type clrType) =>
        new($"A write of {clrType.Name} targets a family outside the caller's families.");

    private static InvalidOperationException NewRootFamilyIdMismatch(Type clrType) =>
        new($"A new {clrType.Name} must use its own ID as its FamilyId.");
}
