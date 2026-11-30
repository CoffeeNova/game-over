using Microsoft.EntityFrameworkCore;

namespace GameOver.Policies.Infrastructure.Persistence;

internal sealed class PoliciesDbContext : DbContext
{
    public const string Schema = "policies";

    public PoliciesDbContext(DbContextOptions<PoliciesDbContext> options)
        : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.HasDefaultSchema(Schema);
}
