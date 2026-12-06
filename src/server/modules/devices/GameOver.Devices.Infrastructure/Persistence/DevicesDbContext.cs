using Microsoft.EntityFrameworkCore;

namespace GameOver.Devices.Infrastructure.Persistence;

internal sealed class DevicesDbContext : DbContext
{
    public const string Schema = "devices";

    public DevicesDbContext(DbContextOptions<DevicesDbContext> options)
        : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.HasDefaultSchema(Schema);
}
