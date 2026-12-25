using GameOver.Policies.Domain.Limits;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Policies.Infrastructure.Data;

internal sealed class ChildPolicyConfiguration : IEntityTypeConfiguration<ChildPolicy>
{
    public void Configure(EntityTypeBuilder<ChildPolicy> builder)
    {
        builder.ToTable("child_policies");
        builder.HasKey(policy => policy.Id);
        builder.Property(policy => policy.Id).ValueGeneratedNever();
        builder.Ignore(policy => policy.DomainEvents);
        builder.Property(policy => policy.Version);
        builder
            .Property(policy => policy.Shared)
            .HasColumnName("shared_limits")
            .HasColumnType("jsonb")
            .HasConversion(LimitsJson.LimitsConverter);
        builder
            .Property(policy => policy.Devices)
            .HasColumnName("device_limits")
            .HasColumnType("jsonb")
            .HasConversion(LimitsJson.DevicesConverter, LimitsJson.DevicesComparer);
        // Not named Version, which is the policy's own version number.
        builder.Property<uint>("RowVersion").IsRowVersion();
        builder.HasIndex(policy => policy.ChildId).IsUnique();
    }
}
