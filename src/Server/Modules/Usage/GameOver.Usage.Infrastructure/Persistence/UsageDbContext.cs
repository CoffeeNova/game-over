using Microsoft.EntityFrameworkCore;

namespace GameOver.Usage.Infrastructure.Persistence;

internal sealed class UsageDbContext : DbContext
{
    public const string Schema = "usage";

    public UsageDbContext(DbContextOptions<UsageDbContext> options)
        : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.HasDefaultSchema(Schema);
}
