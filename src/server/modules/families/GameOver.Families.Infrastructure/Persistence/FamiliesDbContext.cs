using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Families.Infrastructure.Persistence;

internal sealed class FamiliesDbContext : ModuleDbContext
{
    public const string Schema = "families";

    public FamiliesDbContext(DbContextOptions<FamiliesDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfiguration(new FamilyMemberConfiguration());
    }
}
