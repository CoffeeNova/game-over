using GameOver.Devices.Domain.Devices;
using GameOver.Devices.Domain.Pairing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PairingAggregate = GameOver.Devices.Domain.Pairing.Pairing;

namespace GameOver.Devices.Infrastructure.Data;

internal sealed class PairingConfiguration : IEntityTypeConfiguration<PairingAggregate>
{
    private const int PublicKeyMaxLength = 2048;

    public void Configure(EntityTypeBuilder<PairingAggregate> builder)
    {
        builder.ToTable("pairings");
        builder.HasKey(pairing => pairing.Id);
        builder.Property(pairing => pairing.Id).ValueGeneratedNever();
        builder.Ignore(pairing => pairing.DomainEvents);
        builder.Property<uint>("Version").IsRowVersion();
        builder.Property(pairing => pairing.UserCode).HasMaxLength(UserCode.Length).IsFixedLength();
        builder.Property(pairing => pairing.PublicKey).HasMaxLength(PublicKeyMaxLength);
        builder.Property(pairing => pairing.OsVersion).HasMaxLength(ClientVersions.OsVersionMaxLength);
        builder.Property(pairing => pairing.ClientVersion).HasMaxLength(ClientVersions.ClientVersionMaxLength);
        builder.HasIndex(pairing => pairing.ExpiresAt);
        builder.HasIndex(pairing => pairing.UserCode).IsUnique();
        builder.HasIndex(pairing => pairing.DeviceId).IsUnique().HasFilter("device_id IS NOT NULL");
    }
}
