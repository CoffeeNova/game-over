using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Identity.Infrastructure.Data.Configurations;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Identity.Infrastructure.Data;

internal sealed class IdentityDbContext : ModuleDbContext
{
    public const string Schema = "identity";

    public IdentityDbContext(DbContextOptions<IdentityDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfiguration(new ParentConfiguration());
        modelBuilder.ApplyConfiguration(new DeviceIdentityConfiguration());
    }
}
