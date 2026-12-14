using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

// A tracked, unchanged family-owned root whose FamilyId is part of a key: EF cannot mark a key property as modified, so
// no command on the root row checks its stored family when only its owned entities are written.
internal sealed record KeyFamilyRoot(EntityEntry Entry, IReadOnlyForeignKey Ownership)
{
    public Type ClrType => Entry.Metadata.ClrType;

    public Guid FamilyId => (Guid)Entry.Property(nameof(IFamilyOwned.FamilyId)).CurrentValue!;

    // A foreign key to a key that contains FamilyId is matched in the UPDATE or DELETE of the owned row anyway.
    public bool NeedsStoredCheck =>
        Ownership.PrincipalKey.Properties.All(property => property.Name != nameof(IFamilyOwned.FamilyId));
}
