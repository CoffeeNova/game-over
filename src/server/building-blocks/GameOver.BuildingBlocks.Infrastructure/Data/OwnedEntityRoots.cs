using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

// An owned entity stored in its own table is saved without its root row, and the tracker only holds what the caller
// claims about its owners. A change of an owned entity therefore makes the database verify every link of its ownership
// chain, for the stored owner as well as for the claimed one when the owner is reassigned: the foreign key of each
// unchanged owned entity on the chain and the FamilyId of the root are marked as modified. The save then sends UPDATEs
// whose WHERE clauses hold the original (claimed) values, and any link that differs from the stored row fails the whole
// save with a concurrency exception. The foreign keys of owned entities are concurrency tokens through
// FamilyScopeModelCustomizer, so a changed owned entity checks its own link the same way. A root whose FamilyId is a key
// cannot be marked; it is returned instead, so the save can verify its stored family (StoredFamilyVerification).
internal static class OwnedEntityRoots
{
    private enum Version
    {
        Current,
        Original,
    }

    public static IReadOnlyList<KeyFamilyRoot> MarkOwnershipChainsModified(ChangeTracker changeTracker)
    {
        var tracked = changeTracker.Entries().ToList();
        return
        [
            .. tracked
                .Where(IsChangedOwnedEntry)
                .Where(entry => IsFamilyOwnedRoot(RootType(entry.Metadata)))
                .SelectMany(entry => MarkChains(entry, tracked))
                .Distinct(),
        ];
    }

    public static IReadOnlyEntityType RootType(IReadOnlyEntityType entityType)
    {
        while (entityType.FindOwnership() is { } ownership)
            entityType = ownership.PrincipalEntityType;
        return entityType.GetRootType();
    }

    private static bool IsChangedOwnedEntry(EntityEntry entry) =>
        entry.Metadata.IsOwned() && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted;

    private static bool IsFamilyOwnedRoot(IReadOnlyEntityType rootType) =>
        typeof(IFamilyOwned).IsAssignableFrom(rootType.ClrType);

    private static IEnumerable<KeyFamilyRoot> MarkChains(EntityEntry changed, List<EntityEntry> tracked)
    {
        var current = MarkChain(changed, Version.Current, tracked);
        var original = changed.State == EntityState.Added ? null : MarkChain(changed, Version.Original, tracked);
        return new[] { current, original }.OfType<KeyFamilyRoot>();
    }

    private static KeyFamilyRoot? MarkChain(EntityEntry changed, Version version, List<EntityEntry> tracked)
    {
        var current = changed;
        IReadOnlyForeignKey ownership;
        do
        {
            ownership = current.Metadata.FindOwnership()!;
            var owner = FindOwner(current, version, tracked) ?? throw RootNotTracked(changed.Metadata.ClrType);
            MarkLinkModified(current);
            current = owner;
        } while (current.Metadata.IsOwned());

        return MarkRootModified(current, ownership);
    }

    // Only a foreign key that the customizer made a concurrency token is checked by the database; a key that is part of
    // the primary key is matched anyway, and a link inside the root row is covered by the root's FamilyId.
    private static void MarkLinkModified(EntityEntry entry)
    {
        if (entry.State != EntityState.Unchanged)
            return;

        var tokens = entry.Metadata.FindOwnership()!.Properties.Where(property => property.IsConcurrencyToken);
        foreach (var token in tokens.Where(property => !property.IsKey()))
            entry.Property(token.Name).IsModified = true;
    }

    // The root row is checked by its FamilyId: the UPDATE also holds the alternate key that its owned entity references
    // (a token through the customizer). A key property cannot be marked as modified, so an unchanged root whose FamilyId
    // is a key is handed to the caller, who checks its family against the allowed ones and, unless the foreign key of
    // the owned entity references a key that contains FamilyId, against the stored row.
    private static KeyFamilyRoot? MarkRootModified(EntityEntry root, IReadOnlyForeignKey ownership)
    {
        if (root.State != EntityState.Unchanged)
            return null;

        var familyId = root.Metadata.FindProperty(nameof(IFamilyOwned.FamilyId))!;
        if (familyId.IsKey())
            return new KeyFamilyRoot(root, ownership);

        root.Property(familyId.Name).IsModified = true;
        return null;
    }

    // The owner is matched by key values: an owned entry may have no navigation to it.
    private static EntityEntry? FindOwner(EntityEntry entry, Version version, List<EntityEntry> tracked)
    {
        var ownership = entry.Metadata.FindOwnership()!;
        var ownerKey = ownership.Properties.Select(property => Value(entry, property, version)).ToList();
        return tracked.FirstOrDefault(candidate =>
            ownership.PrincipalEntityType.IsAssignableFrom(candidate.Metadata)
            && ownership
                .PrincipalKey.Properties.Select(property => Value(candidate, property, Version.Current))
                .SequenceEqual(ownerKey)
        );
    }

    private static object? Value(EntityEntry entry, IReadOnlyProperty property, Version version)
    {
        var propertyEntry = entry.Property(property.Name);
        return version == Version.Original && entry.State != EntityState.Added
            ? propertyEntry.OriginalValue
            : propertyEntry.CurrentValue;
    }

    private static InvalidOperationException RootNotTracked(Type clrType) =>
        new($"A write of {clrType.Name} must be saved together with its family-owned root.");
}
