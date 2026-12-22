using GameOver.Devices.Domain.Devices;
using GameOver.Devices.Domain.Pairing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Devices.Infrastructure.Data;

internal sealed class PairingRequestConfiguration : IEntityTypeConfiguration<PairingRequest>
{
    private const int PublicKeyMaxLength = 2048;

    public void Configure(EntityTypeBuilder<PairingRequest> builder)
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
        builder.Property(pairing => pairing.DeviceName).HasMaxLength(Device.NameMaxLength);
        builder.Property(pairing => pairing.CompletionAttempts).HasDefaultValue(0).ValueGeneratedNever();
        builder.HasIndex(pairing => pairing.ConfirmedAt).HasFilter("completed_at IS NULL AND abandoned_at IS NULL");
        builder.HasIndex(pairing => pairing.AbandonedAt).HasFilter("identity_released_at IS NULL");
        builder.HasIndex(pairing => pairing.ExpiresAt);
        builder.HasIndex(pairing => pairing.UserCode).IsUnique();
        builder.HasIndex(pairing => pairing.DeviceId).IsUnique().HasFilter("device_id IS NOT NULL");
    }
}
