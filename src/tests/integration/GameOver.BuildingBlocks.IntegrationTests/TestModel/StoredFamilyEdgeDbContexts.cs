using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Domain;
using GameOver.BuildingBlocks.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.IntegrationTests.TestModel;

// A family-owned root with a composite string primary key and FamilyId as part of an alternate key, so the stored family
// of the root is verified with a locking query whose parameters are strings.
public sealed class CompositeKeyRootDbContext : ModuleDbContext
{
    public const string Schema = "composite_key_root_test";

    public CompositeKeyRootDbContext(DbContextOptions<CompositeKeyRootDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    public DbSet<CompositeKeyRoot> Roots => Set<CompositeKeyRoot>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<CompositeKeyRoot>(root =>
        {
            root.HasKey(e => new { e.Part1, e.Part2 });
            root.HasAlternateKey(e => new
            {
                e.Part1,
                e.Part2,
                e.FamilyId,
            });
            root.OwnsMany(
                e => e.Lines,
                line =>
                {
                    line.ToTable("lines");
                    line.HasKey(e => e.Id);
                    line.Property(e => e.Id).ValueGeneratedNever();
                    line.WithOwner().HasForeignKey(e => new { e.RootPart1, e.RootPart2 });
                }
            );
        });
    }
}

public sealed class CompositeKeyRoot : IFamilyOwned
{
    public required string Part1 { get; init; }

    public required string Part2 { get; init; }

    public required Guid FamilyId { get; init; }

    public List<CompositeKeyLine> Lines { get; } = [];
}

public sealed class CompositeKeyLine
{
    public required Guid Id { get; init; }

    public required string RootPart1 { get; init; }

    public required string RootPart2 { get; init; }

    public required string Text { get; set; }
}

// Auditable roots with lines in their own table: one whose FamilyId is an ordinary column and one whose FamilyId is an
// alternate key.
public sealed class AuditedRootsDbContext : ModuleDbContext
{
    public const string Schema = "audited_roots_test";

    public AuditedRootsDbContext(DbContextOptions<AuditedRootsDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    public DbSet<AuditedRoot> Roots => Set<AuditedRoot>();

    public DbSet<AuditedKeyRoot> KeyRoots => Set<AuditedKeyRoot>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<AuditedRoot>(root =>
        {
            root.HasKey(e => e.Id);
            root.Property(e => e.Id).ValueGeneratedNever();
            root.OwnsMany(
                e => e.Lines,
                line =>
                {
                    line.ToTable("root_lines");
                    line.HasKey(e => e.Id);
                    line.Property(e => e.Id).ValueGeneratedNever();
                }
            );
        });
        modelBuilder.Entity<AuditedKeyRoot>(root =>
        {
            root.HasKey(e => e.Id);
            root.Property(e => e.Id).ValueGeneratedNever();
            root.HasAlternateKey(e => e.FamilyId);
            root.OwnsMany(
                e => e.Lines,
                line =>
                {
                    line.ToTable("key_root_lines");
                    line.HasKey(e => e.Id);
                    line.Property(e => e.Id).ValueGeneratedNever();
                }
            );
        });
    }
}

public sealed class AuditedRoot : IFamilyOwned, IAuditable
{
    public required Guid Id { get; init; }

    public required Guid FamilyId { get; init; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : Set by AuditInterceptor through EF Core.
    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public List<AuditedLine> Lines { get; } = [];
}

public sealed class AuditedKeyRoot : IFamilyOwned, IAuditable
{
    public required Guid Id { get; init; }

    public required Guid FamilyId { get; init; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : Set by AuditInterceptor through EF Core.
    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public List<AuditedLine> Lines { get; } = [];
}

public sealed class AuditedLine
{
    public required Guid Id { get; init; }

    public required string Text { get; set; }
}
