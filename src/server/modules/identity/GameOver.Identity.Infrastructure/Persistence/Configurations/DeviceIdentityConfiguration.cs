using GameOver.Identity.Domain.Devices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Identity.Infrastructure.Persistence.Configurations;

internal sealed class DeviceIdentityConfiguration : IEntityTypeConfiguration<DeviceIdentity>
{
    private const int StatusLength = 20;

    public void Configure(EntityTypeBuilder<DeviceIdentity> builder)
    {
        builder.ToTable("device_identities");
        builder.HasKey(identity => identity.Id);
        builder.Property(identity => identity.Id).HasColumnName("device_id").ValueGeneratedNever();
        builder.Ignore(identity => identity.DomainEvents);
        builder.Ignore(identity => identity.IsActive);
        builder.Property(identity => identity.PublicKey).HasMaxLength(DevicePublicKey.MaxPemLength).IsRequired();
        builder.Property(identity => identity.Issuer).HasMaxLength(ProviderIdentifierLengths.IssuerLength).IsRequired();
        builder
            .Property(identity => identity.Subject)
            .HasMaxLength(ProviderIdentifierLengths.SubjectLength)
            .IsRequired();
        builder.Property(identity => identity.KeyId).HasMaxLength(ProviderIdentifierLengths.KeyIdLength).IsRequired();
        builder.Property(identity => identity.Status).HasConversion<string>().HasMaxLength(StatusLength);
        builder.HasIndex(identity => new { identity.Issuer, identity.Subject }).IsUnique();
    }
}
