using GameOver.Identity.Domain.Verification;
using GameOver.Identity.Infrastructure.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Identity.Infrastructure.Persistence.Configurations;

internal sealed class PendingRegistrationConfiguration : IEntityTypeConfiguration<PendingRegistration>
{
    private const int TokenHashLength = 64;
    private const int LocaleLength = 16;

    public void Configure(EntityTypeBuilder<PendingRegistration> builder)
    {
        builder.ToTable("pending_registrations");
        builder.HasKey(registration => registration.Id);
        builder.Property(registration => registration.Id).ValueGeneratedNever();
        builder.Ignore(registration => registration.DomainEvents);
        builder.Property(registration => registration.TokenHash).HasMaxLength(TokenHashLength).IsRequired();
        builder.Property(registration => registration.PasswordHash).IsRequired();
        builder.Property(registration => registration.Locale).HasMaxLength(LocaleLength).IsRequired();
        builder.HasIndex(registration => registration.TokenHash).IsUnique();
        builder.HasIndex(registration => registration.UserId);
        builder
            .HasOne<ParentUser>()
            .WithMany()
            .HasForeignKey(registration => registration.UserId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_pending_registrations_users_user_id");
    }
}
