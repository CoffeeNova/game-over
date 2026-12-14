using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Domain;
using GameOver.BuildingBlocks.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.IntegrationTests.TestModel;

// A family-owned root with an alternate key that the foreign key of its children in their own table references.
public sealed class AlternateKeyChildrenDbContext : ModuleDbContext
{
    public const string Schema = "alt_key_children_test";

    public AlternateKeyChildrenDbContext(
        DbContextOptions<AlternateKeyChildrenDbContext> options,
        ICallerContext callerContext
    )
        : base(options, callerContext) { }

    public DbSet<AltKeyRoot> Roots => Set<AltKeyRoot>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<AltKeyRoot>(root =>
        {
            root.HasKey(e => e.Id);
            root.Property(e => e.Id).ValueGeneratedNever();
            root.HasAlternateKey(e => e.Code);
            root.OwnsMany(
                e => e.Children,
                child =>
                {
                    child.ToTable("children");
                    child.HasKey(e => e.Id);
                    child.Property(e => e.Id).ValueGeneratedNever();
                    child.WithOwner().HasForeignKey(e => e.RootCode).HasPrincipalKey(e => e.Code);
                }
            );
        });
    }
}

public sealed class AltKeyRoot : IFamilyOwned
{
    public required Guid Id { get; init; }

    public required Guid FamilyId { get; init; }

    public required Guid Code { get; init; }

    public List<AltKeyChild> Children { get; } = [];
}

public sealed class AltKeyChild
{
    public required Guid Id { get; init; }

    public required Guid RootCode { get; init; }

    public required string Text { get; set; }
}

// A family-owned root whose primary key is its FamilyId, with lines in their own table.
public sealed class FamilyKeyRootDbContext : ModuleDbContext
{
    public const string Schema = "family_key_root_test";

    public FamilyKeyRootDbContext(DbContextOptions<FamilyKeyRootDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    public DbSet<FamilyKeyRoot> Roots => Set<FamilyKeyRoot>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<FamilyKeyRoot>(root =>
        {
            root.HasKey(e => e.FamilyId);
            root.Property(e => e.FamilyId).ValueGeneratedNever();
            root.OwnsMany(
                e => e.Lines,
                line =>
                {
                    line.ToTable("lines");
                    line.HasKey(e => e.Id);
                    line.Property(e => e.Id).ValueGeneratedNever();
                    line.WithOwner().HasForeignKey(e => e.RootFamilyId);
                }
            );
        });
    }
}

public sealed class FamilyKeyRoot : IFamilyOwned
{
    public required Guid FamilyId { get; init; }

    public List<FamilyKeyLine> Lines { get; } = [];
}

public sealed class FamilyKeyLine
{
    public required Guid Id { get; init; }

    public required Guid RootFamilyId { get; init; }

    public required string Text { get; set; }
}

// A family-owned root whose FamilyId is an alternate key that the foreign key of its lines does not reference: the
// stored family of a tracked root is verified with a locking query before its owned rows are written.
public sealed class FamilyAlternateKeyDbContext : ModuleDbContext
{
    public const string Schema = "family_alternate_key_test";

    public FamilyAlternateKeyDbContext(
        DbContextOptions<FamilyAlternateKeyDbContext> options,
        ICallerContext callerContext
    )
        : base(options, callerContext) { }

    public DbSet<FamilyAltRoot> Roots => Set<FamilyAltRoot>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<FamilyAltRoot>(root =>
        {
            root.HasKey(e => e.Id);
            root.Property(e => e.Id).ValueGeneratedNever();
            root.HasAlternateKey(e => e.FamilyId);
            root.OwnsMany(
                e => e.Lines,
                line =>
                {
                    line.ToTable("lines");
                    line.HasKey(e => e.Id);
                    line.Property(e => e.Id).ValueGeneratedNever();
                    line.WithOwner().HasForeignKey(e => e.RootId);
                }
            );
        });
    }
}

public sealed class FamilyAltRoot : IFamilyOwned
{
    public required Guid Id { get; init; }

    public required Guid FamilyId { get; init; }

    public List<FamilyAltLine> Lines { get; } = [];
}

public sealed class FamilyAltLine
{
    public required Guid Id { get; init; }

    public required Guid RootId { get; init; }

    public required string Text { get; set; }
}

// A family-owned root whose primary key is its FamilyId and whose lines reference an alternate key.
public sealed class FamilyCodeRootDbContext : ModuleDbContext
{
    public const string Schema = "family_code_root_test";

    public FamilyCodeRootDbContext(DbContextOptions<FamilyCodeRootDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    public DbSet<FamilyCodeRoot> Roots => Set<FamilyCodeRoot>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<FamilyCodeRoot>(root =>
        {
            root.HasKey(e => e.FamilyId);
            root.Property(e => e.FamilyId).ValueGeneratedNever();
            root.HasAlternateKey(e => e.Code);
            root.OwnsMany(
                e => e.Lines,
                line =>
                {
                    line.ToTable("lines");
                    line.HasKey(e => e.Id);
                    line.Property(e => e.Id).ValueGeneratedNever();
                    line.WithOwner().HasForeignKey(e => e.RootCode).HasPrincipalKey(e => e.Code);
                }
            );
        });
    }
}

public sealed class FamilyCodeRoot : IFamilyOwned
{
    public required Guid FamilyId { get; init; }

    public required Guid Code { get; init; }

    public List<FamilyCodeLine> Lines { get; } = [];
}

public sealed class FamilyCodeLine
{
    public required Guid Id { get; init; }

    public required Guid RootCode { get; init; }

    public required string Text { get; set; }
}

// Lines whose primary key contains their foreign key, which is configured as a concurrency token explicitly, and notes
// below the lines in their own table.
public sealed class KeyTokenLinesDbContext : ModuleDbContext
{
    public const string Schema = "key_token_lines_test";

    public KeyTokenLinesDbContext(DbContextOptions<KeyTokenLinesDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    public DbSet<KeyTokenRoot> Roots => Set<KeyTokenRoot>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<KeyTokenRoot>(root =>
        {
            root.HasKey(e => e.Id);
            root.Property(e => e.Id).ValueGeneratedNever();
            root.OwnsMany(
                e => e.Lines,
                line =>
                {
                    line.ToTable("lines");
                    line.HasKey(e => new { e.RootId, e.Id });
                    line.Property(e => e.Id).ValueGeneratedNever();
                    line.WithOwner().HasForeignKey(e => e.RootId);
                    line.Property(e => e.RootId).IsConcurrencyToken();
                    line.OwnsMany(
                        e => e.Notes,
                        note =>
                        {
                            note.ToTable("notes");
                            note.HasKey(e => e.Id);
                            note.Property(e => e.Id).ValueGeneratedNever();
                            note.WithOwner().HasForeignKey(e => new { e.LineRootId, e.LineId });
                        }
                    );
                }
            );
        });
    }
}

public sealed class KeyTokenRoot : IFamilyOwned
{
    public required Guid Id { get; init; }

    public required Guid FamilyId { get; init; }

    public List<KeyTokenLine> Lines { get; } = [];
}

public sealed class KeyTokenLine
{
    public required Guid RootId { get; init; }

    public required Guid Id { get; init; }

    public required string Text { get; set; }

    public List<KeyTokenNote> Notes { get; } = [];
}

public sealed class KeyTokenNote
{
    public required Guid Id { get; init; }

    public required Guid LineRootId { get; init; }

    public required Guid LineId { get; init; }

    public required string Text { get; set; }
}
