using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.IntegrationTests.TestModel;

// A publishing module that forgot AddOutbox(). Its tables are never created: the save is refused before any command.
public sealed class NoOutboxDbContext : ModuleDbContext
{
    public const string Schema = "no_outbox";

    public NoOutboxDbContext(DbContextOptions<NoOutboxDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<TestItem>(item =>
        {
            item.HasKey(e => e.Id);
            item.Property(e => e.Id).ValueGeneratedNever();
        });
    }
}
