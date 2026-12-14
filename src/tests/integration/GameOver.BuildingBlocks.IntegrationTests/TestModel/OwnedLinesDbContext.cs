using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Domain;
using GameOver.BuildingBlocks.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.IntegrationTests.TestModel;

// A family-owned root whose owned types (a collection, a nested collection, a single entity) are stored in their own
// tables, plus one stored in the root row: saving an owned entity of its own table does not touch the root row.
public sealed class OwnedLinesDbContext : ModuleDbContext
{
    public const string Schema = "owned_test";

    public OwnedLinesDbContext(DbContextOptions<OwnedLinesDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    public DbSet<OwnedLinesRoot> Roots => Set<OwnedLinesRoot>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<OwnedLinesRoot>(root =>
        {
            root.HasKey(e => e.Id);
            root.Property(e => e.Id).ValueGeneratedNever();
            root.OwnsMany(
                e => e.Lines,
                line =>
                {
                    line.ToTable("lines");
                    line.HasKey(e => e.Id);
                    line.Property(e => e.Id).ValueGeneratedNever();
                    line.OwnsMany(
                        e => e.Notes,
                        note =>
                        {
                            note.ToTable("notes");
                            note.HasKey(e => e.Id);
                            note.Property(e => e.Id).ValueGeneratedNever();
                        }
                    );
                }
            );
            root.OwnsOne(e => e.Detail, detail => detail.ToTable("details"));
            root.OwnsOne(e => e.Settings);
        });
    }
}

public sealed class OwnedLinesRoot : IFamilyOwned
{
    public required Guid Id { get; init; }

    public required Guid FamilyId { get; init; }

    public OwnedDetail? Detail { get; set; }

    public OwnedSettings? Settings { get; set; }

    public List<OwnedLine> Lines { get; } = [];
}

public sealed class OwnedLine
{
    public required Guid Id { get; init; }

    public required string Text { get; set; }

    public List<OwnedNote> Notes { get; } = [];
}

public sealed class OwnedNote
{
    public required Guid Id { get; init; }

    public required string Text { get; set; }
}

public sealed class OwnedDetail
{
    public required string Text { get; set; }
}

// Stored in the row of its root, unlike the other owned types.
public sealed class OwnedSettings
{
    public required string Theme { get; set; }
}
