using GameOver.Identity.Infrastructure.Accounts;
using Microsoft.AspNetCore.Identity;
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
        RenameTables(builder);
    }

    // Identity names its tables "AspNet..."; the schema already sets them apart (ADR-0020).
    private static void RenameTables(ModelBuilder builder)
    {
        builder.Entity<ParentUser>().ToTable("users");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
    }
}
