using GameOver.Identity.Domain.Parents;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Identity.Infrastructure.Data.Configurations;

internal sealed class ParentConfiguration : IEntityTypeConfiguration<Parent>
{
    // RFC 5321 limits an address to 254 characters.
    private const int EmailLength = 254;

    public void Configure(EntityTypeBuilder<Parent> builder)
    {
        builder.ToTable("parents");
        builder.HasKey(parent => parent.Id);
        builder.Property(parent => parent.Id).ValueGeneratedNever();
        builder.Ignore(parent => parent.DomainEvents);
        builder.Property(parent => parent.Issuer).HasMaxLength(ProviderIdentifierLengths.IssuerLength).IsRequired();
        builder.Property(parent => parent.Subject).HasMaxLength(ProviderIdentifierLengths.SubjectLength).IsRequired();
        builder.Property(parent => parent.Email).HasMaxLength(EmailLength);
        builder.Property(parent => parent.Login).HasMaxLength(ParentLogin.MaxLength);
        builder.HasIndex(parent => new { parent.Issuer, parent.Subject }).IsUnique();
    }
}
