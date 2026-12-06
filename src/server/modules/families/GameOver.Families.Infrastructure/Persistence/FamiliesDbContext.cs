using Microsoft.EntityFrameworkCore;

namespace GameOver.Families.Infrastructure.Persistence;

internal sealed class FamiliesDbContext : DbContext
{
    public const string Schema = "families";

    public FamiliesDbContext(DbContextOptions<FamiliesDbContext> options)
        : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.HasDefaultSchema(Schema);
}
