using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Host.IntegrationTests.Families.ScopeTest;

internal sealed class ScopeTestDbContext : ModuleDbContext
{
    public const string Schema = "scope_test";

    public ScopeTestDbContext(DbContextOptions<ScopeTestDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    public DbSet<ScopedItem> Items => Set<ScopedItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<ScopedItem>(item =>
        {
            item.ToTable("items");
            item.HasKey(e => e.Id);
            item.Property(e => e.Id).ValueGeneratedNever();
        });
    }
}
