using GameOver.Identity.Infrastructure.Accounts;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Identity.Infrastructure.Persistence;

internal sealed class IdentityDbContext
    : Microsoft.AspNetCore.Identity.EntityFrameworkCore.IdentityUserContext<ParentUser, Guid>
{
    public const string Schema = "identity";

    public IdentityDbContext(DbContextOptions<IdentityDbContext> options)
        : base(options) { }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);
        base.OnModelCreating(builder);

        // Identity's own index on this column is not unique.
        builder.Entity<ParentUser>().HasIndex(user => user.NormalizedEmail).IsUnique();
    }
}
