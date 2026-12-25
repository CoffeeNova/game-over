using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Devices.Infrastructure.Data;

internal sealed class DevicesDbContext : ModuleDbContext
{
    public const string Schema = "devices";

    public DevicesDbContext(DbContextOptions<DevicesDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfiguration(new DeviceConfiguration());
        modelBuilder.ApplyConfiguration(new PairingRequestConfiguration());
        modelBuilder.ApplyConfiguration(new DeviceAccountConfiguration());
        modelBuilder.AddOutbox();
    }
}
