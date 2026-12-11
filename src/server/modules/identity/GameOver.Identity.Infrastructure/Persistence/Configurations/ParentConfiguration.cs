using GameOver.Identity.Domain.Parents;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Identity.Infrastructure.Persistence.Configurations;

internal sealed class ParentConfiguration : IEntityTypeConfiguration<Parent>
{
    // RFC 5321 limits an address to 254 characters; OIDC sets no limit on issuer and subject (Zitadel: digits).
    private const int EmailLength = 254;
    private const int IssuerLength = 512;
    private const int SubjectLength = 255;

    public void Configure(EntityTypeBuilder<Parent> builder)
    {
        builder.ToTable("parents");
        builder.HasKey(parent => parent.Id);
        builder.Property(parent => parent.Id).ValueGeneratedNever();
        builder.Ignore(parent => parent.DomainEvents);
        builder.Property(parent => parent.Issuer).HasMaxLength(IssuerLength).IsRequired();
        builder.Property(parent => parent.Subject).HasMaxLength(SubjectLength).IsRequired();
        builder.Property(parent => parent.Email).HasMaxLength(EmailLength);
        builder.HasIndex(parent => new { parent.Issuer, parent.Subject }).IsUnique();
        // Not unique: the copy lags behind the provider, so two parents may briefly carry the same address.
        builder.HasIndex(parent => parent.Email);
    }
}
