using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Policies.Domain.Limits;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Policies.Infrastructure.Data;

internal sealed class ChildPolicyVersionConfiguration : IEntityTypeConfiguration<ChildPolicyVersion>
{
    public void Configure(EntityTypeBuilder<ChildPolicyVersion> builder)
    {
        builder.MapAggregate("child_policy_versions");
        builder.Property(version => version.Version);
        builder.Property(version => version.Shared).StoreAsSharedLimits();
        builder.Property(version => version.Devices).StoreAsDeviceLimits();
        builder.Property(version => version.ChangedAt);
        builder.Property(version => version.ChangedBy);
        builder.Property(version => version.Reason).HasConversion<string>();
        builder.HasIndex(version => new { version.ChildId, version.Version }).IsUnique();
    }
}
