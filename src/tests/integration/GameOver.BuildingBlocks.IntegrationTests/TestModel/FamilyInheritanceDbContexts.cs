using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Domain;
using GameOver.BuildingBlocks.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.BuildingBlocks.IntegrationTests.TestModel;

// One context per inheritance mapping of the same family-owned hierarchy: model creation decides which mappings are
// allowed, so each mapping needs its own model.
public sealed class TablePerTypeStrategyDbContext : ModuleDbContext
{
    public const string Schema = "tpt_strategy_test";

    public TablePerTypeStrategyDbContext(
        DbContextOptions<TablePerTypeStrategyDbContext> options,
        ICallerContext callerContext
    )
        : base(options, callerContext) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<InheritanceRoot>().HasKey(e => e.Id);
        modelBuilder.Entity<InheritanceRoot>().UseTptMappingStrategy();
        modelBuilder.Entity<InheritanceDerived>();
    }
}

public sealed class TablePerTypeTablesDbContext : ModuleDbContext
{
    public const string Schema = "tpt_tables_test";

    public TablePerTypeTablesDbContext(
        DbContextOptions<TablePerTypeTablesDbContext> options,
        ICallerContext callerContext
    )
        : base(options, callerContext) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<InheritanceRoot>().HasKey(e => e.Id);
        modelBuilder.Entity<InheritanceRoot>().ToTable("roots");
        modelBuilder.Entity<InheritanceDerived>().ToTable("derived");
    }
}

public sealed class TablePerHierarchyDbContext : ModuleDbContext
{
    public const string Schema = "tph_test";

    public TablePerHierarchyDbContext(
        DbContextOptions<TablePerHierarchyDbContext> options,
        ICallerContext callerContext
    )
        : base(options, callerContext) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<InheritanceRoot>().HasKey(e => e.Id);
        modelBuilder.Entity<InheritanceRoot>().ToTable("roots");
        modelBuilder.Entity<InheritanceDerived>().ToTable("roots");
    }
}

public sealed class TablePerConcreteTypeDbContext : ModuleDbContext
{
    public const string Schema = "tpc_test";

    public TablePerConcreteTypeDbContext(
        DbContextOptions<TablePerConcreteTypeDbContext> options,
        ICallerContext callerContext
    )
        : base(options, callerContext) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<InheritanceRoot>().HasKey(e => e.Id);
        modelBuilder.Entity<InheritanceRoot>().UseTpcMappingStrategy();
        modelBuilder.Entity<InheritanceDerived>();
    }
}

// Neither a table-per-type hierarchy nor a nested owned entity with an alternate ownership key is family-owned here.
public sealed class NonFamilyDbContext : ModuleDbContext
{
    public const string Schema = "non_family_test";

    public NonFamilyDbContext(DbContextOptions<NonFamilyDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<PlainRoot>().HasKey(e => e.Id);
        modelBuilder.Entity<PlainRoot>().UseTptMappingStrategy();
        modelBuilder.Entity<PlainDerived>();
        modelBuilder.Entity<PlainOwner>(owner =>
        {
            owner.HasKey(e => e.Id);
            owner.OwnsMany(e => e.Lines, AlternateKeyLines.Configure);
        });
    }
}

public sealed class NestedAlternateKeyDbContext : ModuleDbContext
{
    public const string Schema = "nested_alternate_key_test";

    public NestedAlternateKeyDbContext(
        DbContextOptions<NestedAlternateKeyDbContext> options,
        ICallerContext callerContext
    )
        : base(options, callerContext) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<AlternateKeyRoot>(root =>
        {
            root.HasKey(e => e.Id);
            root.OwnsMany(e => e.Lines, AlternateKeyLines.Configure);
        });
    }
}

public static class AlternateKeyLines
{
    // The notes of a line reference its alternate key instead of its primary key.
    public static void Configure<TRoot>(OwnedNavigationBuilder<TRoot, AlternateKeyLine> line)
        where TRoot : class
    {
        line.ToTable("lines");
        line.HasKey(e => e.Id);
        line.OwnsMany(
            e => e.Notes,
            note =>
            {
                note.ToTable("notes");
                note.HasKey(e => e.Id);
                note.WithOwner().HasForeignKey(e => e.LineCode).HasPrincipalKey(e => e.Code);
            }
        );
    }
}

public sealed class AlternateKeyRoot : IFamilyOwned
{
    public Guid Id { get; init; }

    public Guid FamilyId { get; init; }

    public List<AlternateKeyLine> Lines { get; } = [];
}

public sealed class AlternateKeyLine
{
    public Guid Id { get; init; }

    public Guid Code { get; init; }

    public List<AlternateKeyNote> Notes { get; } = [];
}

public sealed class AlternateKeyNote
{
    public Guid Id { get; init; }

    public Guid LineCode { get; init; }
}

public class InheritanceRoot : IFamilyOwned
{
    public Guid Id { get; init; }

    public Guid FamilyId { get; init; }
}

public sealed class InheritanceDerived : InheritanceRoot
{
    public string? Text { get; set; }
}

public class PlainRoot
{
    public Guid Id { get; init; }
}

public sealed class PlainDerived : PlainRoot
{
    public string? Text { get; set; }
}

public sealed class PlainOwner
{
    public Guid Id { get; init; }

    public List<AlternateKeyLine> Lines { get; } = [];
}
