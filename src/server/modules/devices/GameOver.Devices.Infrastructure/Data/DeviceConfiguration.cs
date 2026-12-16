using GameOver.Devices.Domain;
using GameOver.Devices.Domain.Devices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Devices.Infrastructure.Data;

internal sealed class DeviceConfiguration : IEntityTypeConfiguration<Device>
{
    public void Configure(EntityTypeBuilder<Device> builder)
    {
        builder.ToTable("devices");
        builder.HasKey(device => device.Id);
        builder.Property(device => device.Id).ValueGeneratedNever();
        builder.Ignore(device => device.DomainEvents);
        builder.Property(device => device.Name).HasMaxLength(Device.NameMaxLength);
        builder.Property(device => device.Platform).HasConversion<string>();
        builder.Property(device => device.OsVersion).HasMaxLength(ClientText.OsVersionMaxLength);
        builder.Property(device => device.ClientVersion).HasMaxLength(ClientText.ClientVersionMaxLength);
        builder.HasIndex(device => device.FamilyId);
    }
}
