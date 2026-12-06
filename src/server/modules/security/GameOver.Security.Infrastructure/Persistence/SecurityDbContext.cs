using Microsoft.EntityFrameworkCore;

namespace GameOver.Security.Infrastructure.Persistence;

internal sealed class SecurityDbContext : DbContext
{
    public const string Schema = "security";

    public SecurityDbContext(DbContextOptions<SecurityDbContext> options)
        : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.HasDefaultSchema(Schema);
}
