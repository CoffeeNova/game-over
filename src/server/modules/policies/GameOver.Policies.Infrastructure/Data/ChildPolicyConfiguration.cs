using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Policies.Domain.Limits;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Policies.Infrastructure.Data;

internal sealed class ChildPolicyConfiguration : IEntityTypeConfiguration<ChildPolicy>
{
    public void Configure(EntityTypeBuilder<ChildPolicy> builder)
    {
        builder.MapAggregate("child_policies");
        builder.Property(policy => policy.Version);
        builder.Property(policy => policy.Shared).StoreAsSharedLimits();
        builder.Property(policy => policy.Devices).StoreAsDeviceLimits();
        // Not named Version, which is the policy's own version number.
        builder.Property<uint>("RowVersion").IsRowVersion();
        builder.HasIndex(policy => policy.ChildId).IsUnique();
    }
}
