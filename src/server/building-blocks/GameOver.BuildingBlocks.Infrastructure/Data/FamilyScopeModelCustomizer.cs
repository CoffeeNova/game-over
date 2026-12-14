using System.Linq.Expressions;
using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

// An empty family list matches nothing: the scope fails closed (ADR-0014).
internal sealed class FamilyScopeModelCustomizer : ModelCustomizer
{
    private static readonly Expression<Func<ModuleDbContext, IFamilyOwned, bool>> _familyScopeTemplate = (
        context,
        entity
    ) => context.FamilyScopeIds.Contains(entity.FamilyId);

    public FamilyScopeModelCustomizer(ModelCustomizerDependencies dependencies)
        : base(dependencies) { }

    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        base.Customize(modelBuilder, context);
        if (context is not ModuleDbContext moduleContext)
            throw NotModuleContext(context.GetType());

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            ApplyFamilyScope(entityType, moduleContext);
            EnsureOwnershipUsesPrimaryKey(entityType);
            MarkOwnershipAsConcurrencyToken(entityType);
        }
    }

    // The write guard follows a nested owned row to its root through the key values of each owner. An alternate key
    // of an owned owner is not verified on that chain, so the model rejects it.
    private static void EnsureOwnershipUsesPrimaryKey(IMutableEntityType entityType)
    {
        if (!NeedsOwnershipToken(entityType))
            return;

        var ownership = entityType.FindOwnership()!;
        if (ownership.PrincipalEntityType.IsOwned() && !ownership.PrincipalKey.IsPrimaryKey())
            throw AlternateOwnershipKey(entityType.ClrType);
    }

    // The foreign key of an owned entity with its own table and its own key is matched in the database on UPDATE and
    // DELETE, so a detached row whose in-memory owner differs from the stored one is no match. A foreign key that is
    // part of the key is matched anyway; a type in the row of its owner has no row of its own.
    // An alternate key of the root that the foreign key references is a token as well: the claimed key of the root is
    // then matched in the database too, so a root that claims the key of another family's root is no match.
    private static void MarkOwnershipAsConcurrencyToken(IMutableEntityType entityType)
    {
        if (!NeedsOwnershipToken(entityType))
            return;

        var ownership = entityType.FindOwnership()!;
        foreach (var property in ownership.Properties.Concat(ownership.PrincipalKey.Properties))
        {
            if (!property.IsPrimaryKey())
                property.IsConcurrencyToken = true;
        }
    }

    private static bool NeedsOwnershipToken(IMutableEntityType entityType) =>
        entityType.FindOwnership() is not null
        && !entityType.IsMappedToJson()
        && !SharesRowWithOwner(entityType)
        && typeof(IFamilyOwned).IsAssignableFrom(OwnedEntityRoots.RootType(entityType).ClrType);

    private static bool SharesRowWithOwner(IReadOnlyEntityType entityType)
    {
        var owner = entityType.FindOwnership()!.PrincipalEntityType;
        return entityType.GetTableName() == owner.GetTableName() && entityType.GetSchema() == owner.GetSchema();
    }

    private static void ApplyFamilyScope(IMutableEntityType entityType, ModuleDbContext context)
    {
        if (!typeof(IFamilyOwned).IsAssignableFrom(entityType.ClrType))
            return;

        // A derived type is covered by the filter of its root; the root must be family-owned too, or the type fails open.
        if (entityType.IsOwned() || entityType.BaseType is not null)
        {
            EnsureFilteredByRoot(entityType);
            EnsureSharesRootTable(entityType);
            return;
        }

        entityType.SetQueryFilter(FamilyScope.FilterName, BuildFamilyScopeFilter(context, entityType.ClrType));
        MarkFamilyIdAsConcurrencyToken(entityType);
    }

    // UPDATE and DELETE then also match the original FamilyId in the database, so a detached entity with a tampered
    // FamilyId cannot touch the row of another family: the save fails with a concurrency exception. Derived types
    // (table per hierarchy or concrete type) and owned types are saved through a row that carries FamilyId or through
    // their root's row. Raw SQL and ExecuteUpdate/ExecuteDelete bypass this.
    private static void MarkFamilyIdAsConcurrencyToken(IMutableEntityType entityType)
    {
        var familyId = entityType.FindProperty(nameof(IFamilyOwned.FamilyId))
            ?? throw UnmappedFamilyId(entityType.ClrType);
        familyId.IsConcurrencyToken = true;
    }

    // A derived type in its own table next to the root table (table per type) is updated without a command on the root
    // row, so the FamilyId token of the root would never be checked. Table per hierarchy and table per concrete type
    // carry FamilyId in the row that is written.
    private static void EnsureSharesRootTable(IMutableEntityType entityType)
    {
        if (entityType.IsOwned())
            return;

        var root = entityType.GetRootType();
        var strategy = root.GetMappingStrategy();
        if (strategy == RelationalAnnotationNames.TpcMappingStrategy)
            return;

        if (strategy == RelationalAnnotationNames.TptMappingStrategy || !SharesTable(entityType, root))
            throw TablePerTypeFamilyOwnedType(entityType.ClrType);
    }

    private static bool SharesTable(IReadOnlyEntityType entityType, IReadOnlyEntityType root) =>
        entityType.GetTableName() == root.GetTableName() && entityType.GetSchema() == root.GetSchema();

    private static void EnsureFilteredByRoot(IMutableEntityType entityType)
    {
        var root = entityType.IsOwned() ? entityType.FindOwnership()?.PrincipalEntityType : entityType.GetRootType();
        if (root is null || !typeof(IFamilyOwned).IsAssignableFrom(root.ClrType))
            throw UnscopedFamilyOwnedType(entityType.ClrType);
    }

    private static InvalidOperationException NotModuleContext(Type contextType) =>
        new($"{contextType.Name} must derive from {nameof(ModuleDbContext)}.");

    private static InvalidOperationException UnmappedFamilyId(Type clrType) =>
        new($"{clrType.Name} implements {nameof(IFamilyOwned)} but its {nameof(IFamilyOwned.FamilyId)} is not mapped.");

    private static InvalidOperationException UnscopedFamilyOwnedType(Type clrType) =>
        new($"{clrType.Name} implements {nameof(IFamilyOwned)} but is not covered by a family-owned root entity.");

    private static InvalidOperationException TablePerTypeFamilyOwnedType(Type clrType) =>
        new(
            $"{clrType.Name} implements {nameof(IFamilyOwned)} and must not be mapped to its own table (table per type)."
        );

    private static InvalidOperationException AlternateOwnershipKey(Type clrType) =>
        new(
            $"{clrType.Name} is a nested owned entity of a family-owned root and must reference the primary key of its owner."
        );

    // The template is typed; only its parameters are rebound to this context and to the entity CLR type.
    private static LambdaExpression BuildFamilyScopeFilter(ModuleDbContext context, Type entityClrType)
    {
        var entity = Expression.Parameter(entityClrType, "entity");
        var body = ReplacingExpressionVisitor.Replace(
            [_familyScopeTemplate.Parameters[0], _familyScopeTemplate.Parameters[1]],
            [Expression.Constant(context, context.GetType()), entity],
            _familyScopeTemplate.Body
        );
        return Expression.Lambda(body, entity);
    }
}
