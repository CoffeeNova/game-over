using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.IntegrationTests.TestModel;

public sealed class TestDbContext : DbContext
{
    public const string Schema = "test";

    public TestDbContext(DbContextOptions<TestDbContext> options)
        : base(options) { }

    public Guid CurrentFamilyId { get; set; }

    public DbSet<TestItem> Items => Set<TestItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<TestItem>(item =>
        {
            item.ToTable("items");
            item.HasKey(e => e.Id);
            item.Property(e => e.Id).ValueGeneratedNever();
            item.Property(e => e.Name).HasMaxLength(100);
            item.HasQueryFilter(e => e.FamilyId == CurrentFamilyId);
        });
    }
}
