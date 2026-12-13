using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Security.Infrastructure.Persistence;

internal sealed class SecurityDbContext : ModuleDbContext
{
    public const string Schema = "security";

    public SecurityDbContext(DbContextOptions<SecurityDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.HasDefaultSchema(Schema);
}
