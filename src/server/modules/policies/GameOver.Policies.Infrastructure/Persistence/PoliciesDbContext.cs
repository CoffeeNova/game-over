using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Policies.Infrastructure.Persistence;

internal sealed class PoliciesDbContext : ModuleDbContext
{
    public const string Schema = "policies";

    public PoliciesDbContext(DbContextOptions<PoliciesDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.HasDefaultSchema(Schema);
}
