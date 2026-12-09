using GameOver.Identity.Infrastructure.Accounts;
using GameOver.Identity.Infrastructure.Persistence.Configurations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Identity.Infrastructure.Persistence;

internal sealed class IdentityDbContext
    : Microsoft.AspNetCore.Identity.EntityFrameworkCore.IdentityUserContext<ParentUser, Guid>
{
    public const string Schema = "identity";

    private const int LocaleLength = 16;

    private static readonly DateTimeOffset _createdAtDefault = new(2026, 12, 8, 0, 0, 0, TimeSpan.Zero);

    public IdentityDbContext(DbContextOptions<IdentityDbContext> options)
        : base(options) { }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);
        base.OnModelCreating(builder);

        // Identity's own index on this column is not unique.
        builder.Entity<ParentUser>().HasIndex(user => user.NormalizedEmail).IsUnique();
        ConfigureUser(builder);
        builder.ApplyConfiguration(new PendingRegistrationConfiguration());
        builder.ApplyConfiguration(new SentEmailConfiguration());
        RenameTables(builder);
    }

    // The default only fills rows that existed before the column; the code sets CreatedAt for every new row.
    // A literal, not a database function: migrations hold no logic (backend.md).
    private static void ConfigureUser(ModelBuilder builder)
    {
        builder.Entity<ParentUser>().Property(user => user.Locale).HasMaxLength(LocaleLength);
        builder.Entity<ParentUser>().Property(user => user.CreatedAt).HasDefaultValue(_createdAtDefault);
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
