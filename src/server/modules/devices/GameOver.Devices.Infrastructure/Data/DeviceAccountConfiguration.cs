using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Devices.Domain.Accounts;
using GameOver.Devices.Domain.Devices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Devices.Infrastructure.Data;

internal sealed class DeviceAccountConfiguration : IEntityTypeConfiguration<DeviceAccount>
{
    public void Configure(EntityTypeBuilder<DeviceAccount> builder)
    {
        builder.MapAggregate("device_accounts");
        builder.Property(account => account.Sid).HasMaxLength(AccountSid.MaxLength);
        builder.Property(account => account.DisplayName).HasMaxLength(AccountName.MaxLength);
        builder.HasOne<Device>().WithMany().HasForeignKey(account => account.DeviceId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(account => new { account.DeviceId, account.Sid }).IsUnique();
        builder.HasIndex(account => account.ChildId);
        builder.HasIndex(account => account.RemovedAt);
    }
}
