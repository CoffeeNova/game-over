using System.Globalization;
using EFCore.NamingConventions.Internal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace GameOver.BuildingBlocks.Infrastructure.Persistence;

// UseSnakeCaseNamingConvention() keeps names that OnModelCreating sets explicitly, such as ASP.NET Core Identity's
// ToTable("AspNetUsers") and HasDatabaseName("EmailIndex"). This rewrites those names after OnModelCreating, so every
// module follows ADR-0020 without its own configuration. It reuses the package's rewriter (public, but in its Internal
// namespace) so explicit and conventional names follow the same rules; replace it if a package update removes it.
internal sealed class SnakeCaseModelCustomizer : ModelCustomizer
{
    private static readonly SnakeCaseNameRewriter _rewriter = new(CultureInfo.InvariantCulture);

    public SnakeCaseModelCustomizer(ModelCustomizerDependencies dependencies)
        : base(dependencies) { }

    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        base.Customize(modelBuilder, context);
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            RewriteNames(entityType);
    }

    private static void RewriteNames(IMutableEntityType entityType)
    {
        RewriteName(entityType, RelationalAnnotationNames.TableName);
        foreach (var property in entityType.GetDeclaredProperties())
            RewriteName(property, RelationalAnnotationNames.ColumnName);
        foreach (var key in entityType.GetDeclaredKeys())
            RewriteName(key, RelationalAnnotationNames.Name);
        foreach (var foreignKey in entityType.GetDeclaredForeignKeys())
            RewriteName(foreignKey, RelationalAnnotationNames.Name);
        foreach (var index in entityType.GetDeclaredIndexes())
            RewriteName(index, RelationalAnnotationNames.Name);
    }

    private static void RewriteName(IMutableAnnotatable item, string annotationName)
    {
        if (item.FindAnnotation(annotationName)?.Value is string name && name.Any(char.IsUpper))
            item.SetAnnotation(annotationName, _rewriter.RewriteName(name));
    }
}
