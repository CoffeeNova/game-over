using GameOver.Policies.Domain.Limits;
using GameOver.Shared.Policy.Limits;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Policies.Infrastructure.Data;

internal static class LimitsColumnExtensions
{
    private const string ColumnType = "jsonb";

    extension(PropertyBuilder<DailyLimits> property)
    {
        public void StoreAsSharedLimits() =>
            property.HasColumnName("shared_limits").HasColumnType(ColumnType).HasConversion(LimitsJson.LimitsConverter);
    }

    extension(PropertyBuilder<IReadOnlyList<DeviceLimits>> property)
    {
        public void StoreAsDeviceLimits() =>
            property
                .HasColumnName("device_limits")
                .HasColumnType(ColumnType)
                .HasConversion(LimitsJson.DevicesConverter, LimitsJson.DevicesComparer);
    }
}
