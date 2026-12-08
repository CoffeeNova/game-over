using GameOver.Identity.Domain.Verification;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Identity.Infrastructure.Persistence.Configurations;

// No foreign key to users: the log outlives a deleted account until its own cleanup.
internal sealed class SentEmailConfiguration : IEntityTypeConfiguration<SentEmail>
{
    private const int KindLength = 32;

    public void Configure(EntityTypeBuilder<SentEmail> builder)
    {
        builder.ToTable("sent_emails");
        builder.HasKey(sent => sent.Id);
        builder.Property(sent => sent.Id).ValueGeneratedNever();
        builder.Ignore(sent => sent.DomainEvents);
        builder.Property(sent => sent.Kind).HasConversion<string>().HasMaxLength(KindLength);
        builder.HasIndex(sent => new { sent.UserId, sent.SentAt });
        builder.HasIndex(sent => sent.SentAt);
    }
}
