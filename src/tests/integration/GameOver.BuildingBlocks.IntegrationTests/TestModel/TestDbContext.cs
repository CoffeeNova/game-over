using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.IntegrationTests.TestModel;

public sealed class TestDbContext : ModuleDbContext
{
    public const string Schema = "test";
    public const string NotArchivedFilter = "NotArchived";

    public TestDbContext(DbContextOptions<TestDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    public DbSet<TestItem> Items => Set<TestItem>();

    public DbSet<TestGroup> Groups => Set<TestGroup>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.AddOutbox();
        modelBuilder.Entity<TestGroup>(group =>
        {
            group.MapAggregate("groups");
        });
        modelBuilder.Entity<TestItem>(item =>
        {
            item.MapAggregate("items");
            item.Property(e => e.Name).HasMaxLength(100);
            item.HasQueryFilter(NotArchivedFilter, e => !e.IsArchived);
        });
    }
}
