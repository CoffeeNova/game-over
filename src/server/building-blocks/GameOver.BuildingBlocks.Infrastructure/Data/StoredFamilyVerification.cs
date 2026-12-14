using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

// Verifies the stored family of a tracked root whose FamilyId is a key (see KeyFamilyRoot). The query locks the stored row
// (FOR SHARE) and runs inside the transaction of the save, so a concurrent change or reassignment of the row waits for
// the save to finish and a change that is already committed makes the query find nothing. The caller owns that
// transaction; nothing here begins, commits, or disposes one.
internal static class StoredFamilyVerification
{
    public static void Verify(ModuleDbContext context, IReadOnlyList<KeyFamilyRoot> roots)
    {
        foreach (var check in Plan(context, roots))
        {
            if (context.Database.SqlQueryRaw<int>(check.Sql, check.Parameters).ToList().Count == 0)
                throw StoredFamilyDiffers(check.Root);
        }
    }

    public static async Task Verify(
        ModuleDbContext context,
        IReadOnlyList<KeyFamilyRoot> roots,
        CancellationToken cancellationToken
    )
    {
        foreach (var check in Plan(context, roots))
        {
            var stored = await context
                .Database.SqlQueryRaw<int>(check.Sql, check.Parameters)
                .ToListAsync(cancellationToken);
            if (stored.Count == 0)
                throw StoredFamilyDiffers(check.Root);
        }
    }

    // Roots are locked in a fixed order, so two saves that lock the same roots cannot wait for each other.
    private static List<StoredFamilyCheck> Plan(ModuleDbContext context, IReadOnlyList<KeyFamilyRoot> roots)
    {
        var helper = context.GetService<ISqlGenerationHelper>();
        return
        [
            .. roots
                .Select(root => Check(root, helper))
                .DistinctBy(check => (check.Sql, string.Join('|', check.Parameters)))
                .OrderBy(check => check.Sql, StringComparer.Ordinal)
                .ThenBy(check => string.Join('|', check.Parameters), StringComparer.Ordinal),
        ];
    }

    private static StoredFamilyCheck Check(KeyFamilyRoot root, ISqlGenerationHelper helper)
    {
        var entityType = root.Entry.Metadata;
        var table = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table) ?? throw NoTable(root.ClrType);
        var properties = root
            .Ownership.PrincipalKey.Properties.Select(property => root.Entry.Property(property.Name).Metadata)
            .Append(root.Entry.Property(nameof(IFamilyOwned.FamilyId)).Metadata)
            .ToList();
        var conditions = properties.Select(
            (property, index) =>
                $"{helper.DelimitIdentifier(property.GetColumnName(table) ?? throw NoTable(root.ClrType))} = {{{index}}}"
        );
        var sql =
            $"SELECT 1 AS \"Value\" FROM {helper.DelimitIdentifier(table.Name, table.Schema)} WHERE {string.Join(" AND ", conditions)} FOR SHARE";
        return new StoredFamilyCheck(root, sql, [.. properties.Select(property => ProviderValue(root, property))]);
    }

    private static object ProviderValue(KeyFamilyRoot root, IProperty property)
    {
        var value = root.Entry.Property(property.Name).CurrentValue;
        return property.GetTypeMapping().Converter?.ConvertToProvider(value) ?? value!;
    }

    private static DbUpdateConcurrencyException StoredFamilyDiffers(KeyFamilyRoot root) =>
        new($"The stored {root.ClrType.Name} does not belong to the family that the write claims.");

    private static InvalidOperationException NoTable(Type clrType) =>
        new($"The stored family of {clrType.Name} cannot be verified because it is not mapped to a table.");

    private sealed record StoredFamilyCheck(KeyFamilyRoot Root, string Sql, object[] Parameters);
}
