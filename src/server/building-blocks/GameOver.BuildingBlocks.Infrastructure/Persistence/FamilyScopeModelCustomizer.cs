using System.Linq.Expressions;
using GameOver.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;

namespace GameOver.BuildingBlocks.Infrastructure.Persistence;

// Applies the named FamilyScope query filter to every entity type that implements IFamilyOwned, so no module writes
// filter code. An empty family list matches nothing.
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
            ApplyFamilyScope(entityType, moduleContext);
    }

    private static void ApplyFamilyScope(IMutableEntityType entityType, ModuleDbContext context)
    {
        if (!typeof(IFamilyOwned).IsAssignableFrom(entityType.ClrType))
            return;

        // A derived type is covered by the filter of its root; the root must be family-owned too, or the type fails open.
        if (entityType.IsOwned() || entityType.BaseType is not null)
        {
            EnsureFilteredByRoot(entityType);
            return;
        }

        entityType.SetQueryFilter(FamilyScope.FilterName, BuildFamilyScopeFilter(context, entityType.ClrType));
    }

    private static void EnsureFilteredByRoot(IMutableEntityType entityType)
    {
        var root = entityType.IsOwned() ? entityType.FindOwnership()?.PrincipalEntityType : entityType.GetRootType();
        if (root is null || !typeof(IFamilyOwned).IsAssignableFrom(root.ClrType))
            throw UnscopedFamilyOwnedType(entityType.ClrType);
    }

    private static InvalidOperationException NotModuleContext(Type contextType) =>
        new($"{contextType.Name} must derive from {nameof(ModuleDbContext)}.");

    private static InvalidOperationException UnscopedFamilyOwnedType(Type clrType) =>
        new($"{clrType.Name} implements {nameof(IFamilyOwned)} but is not covered by a family-owned root entity.");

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
