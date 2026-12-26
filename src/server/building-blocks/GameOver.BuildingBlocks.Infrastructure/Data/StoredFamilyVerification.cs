using System.Globalization;
using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

// Verifies the stored family of a tracked root whose FamilyId is a key (see KeyFamilyRoot). The query locks the stored row
// (FOR SHARE) and runs inside the transaction of the save, so a concurrent change or reassignment of the row waits for
// the save to finish and a change that is already committed makes the query find nothing. The caller owns that
// transaction; nothing here begins, commits, or disposes one. Inside a transaction of another owner the checks run
// behind a savepoint, so a failing or cancelled query does not abort that transaction.
internal static class StoredFamilyVerification
{
    private const string SavepointName = "family_verification";

    // Returns the identity of every check that ran, so the save interceptor can tell checks that never ran.
    public static IReadOnlySet<string> Verify(
        ModuleDbContext context,
        IReadOnlyList<KeyFamilyRoot> roots,
        bool useSavepoint
    )
    {
        var checks = Plan(context, roots);
        if (useSavepoint)
            RunWithSavepoint(context, checks);
        else
            RunChecks(context, checks);
        return KeysOf(checks);
    }

    public static async Task<IReadOnlySet<string>> Verify(
        ModuleDbContext context,
        IReadOnlyList<KeyFamilyRoot> roots,
        bool useSavepoint,
        CancellationToken cancellationToken
    )
    {
        var checks = Plan(context, roots);
        if (useSavepoint)
            await RunWithSavepointAsync(context, checks, cancellationToken);
        else
            await RunChecksAsync(context, checks, cancellationToken);
        return KeysOf(checks);
    }

    // The save interceptor runs after the verification and after any SavingChanges handler. A root that needs a check
    // and was not verified (added by a handler) fails the save before the write.
    public static void EnsureVerified(
        ModuleDbContext context,
        IReadOnlyList<KeyFamilyRoot> roots,
        IReadOnlySet<string> verified
    )
    {
        var helper = context.GetService<ISqlGenerationHelper>();
        var unverified = roots
            .Select(root => Check(root, helper))
            .FirstOrDefault(check => !verified.Contains(check.Key));
        if (unverified is not null)
            throw StoredFamilyDiffers(unverified.Root);
    }

    private static void RunWithSavepoint(ModuleDbContext context, List<StoredFamilyCheck> checks)
    {
        var transaction = context.Database.CurrentTransaction!;
        transaction.CreateSavepoint(SavepointName);
        try
        {
            RunChecks(context, checks);
        }
        catch
        {
            transaction.RollbackToSavepoint(SavepointName);
            throw;
        }

        transaction.ReleaseSavepoint(SavepointName);
    }

    private static void RunChecks(ModuleDbContext context, List<StoredFamilyCheck> checks)
    {
        foreach (var check in checks)
        {
            if (context.Database.SqlQueryRaw<int>(check.Sql, check.Parameters).ToList().Count == 0)
                throw StoredFamilyDiffers(check.Root);
        }
    }

    private static async Task RunWithSavepointAsync(
        ModuleDbContext context,
        List<StoredFamilyCheck> checks,
        CancellationToken cancellationToken
    )
    {
        var transaction = context.Database.CurrentTransaction!;
        await transaction.CreateSavepointAsync(SavepointName, cancellationToken);
        try
        {
            await RunChecksAsync(context, checks, cancellationToken);
        }
        catch
        {
            // The token may be the reason for the failure, so the rollback must not use it.
            await transaction.RollbackToSavepointAsync(SavepointName, CancellationToken.None);
            throw;
        }

        await transaction.ReleaseSavepointAsync(SavepointName, cancellationToken);
    }

    private static async Task RunChecksAsync(
        ModuleDbContext context,
        List<StoredFamilyCheck> checks,
        CancellationToken cancellationToken
    )
    {
        foreach (var check in checks)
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
                .DistinctBy(check => check.Key)
                .OrderBy(check => check.Key, StringComparer.Ordinal),
        ];
    }

    private static HashSet<string> KeysOf(List<StoredFamilyCheck> checks) => [.. checks.Select(check => check.Key)];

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

    private sealed record StoredFamilyCheck(KeyFamilyRoot Root, string Sql, object[] Parameters)
    {
        // Length-prefixed, so different composite keys never produce the same text ("a|b","c" versus "a","b|c").
        public string Key { get; } =
            Sql + string.Concat(Parameters.Select(parameter => $"\n{Text(parameter).Length}:{Text(parameter)}"));

        private static string Text(object parameter) =>
            Convert.ToString(parameter, CultureInfo.InvariantCulture) ?? string.Empty;
    }
}
