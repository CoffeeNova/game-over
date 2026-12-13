using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Usage.Infrastructure.Persistence;

internal sealed class UsageDbContext : ModuleDbContext
{
    public const string Schema = "usage";

    public UsageDbContext(DbContextOptions<UsageDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.HasDefaultSchema(Schema);
}
