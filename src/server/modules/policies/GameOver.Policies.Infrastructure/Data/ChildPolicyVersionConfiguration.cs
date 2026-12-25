using GameOver.Policies.Domain.Limits;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Policies.Infrastructure.Data;

internal sealed class ChildPolicyVersionConfiguration : IEntityTypeConfiguration<ChildPolicyVersion>
{
    public void Configure(EntityTypeBuilder<ChildPolicyVersion> builder)
    {
        builder.ToTable("child_policy_versions");
        builder.HasKey(version => version.Id);
        builder.Property(version => version.Id).ValueGeneratedNever();
        builder.Ignore(version => version.DomainEvents);
        builder.Property(version => version.Version);
        builder
            .Property(version => version.Shared)
            .HasColumnName("shared_limits")
            .HasColumnType("jsonb")
            .HasConversion(LimitsJson.LimitsConverter);
        builder
            .Property(version => version.Devices)
            .HasColumnName("device_limits")
            .HasColumnType("jsonb")
            .HasConversion(LimitsJson.DevicesConverter, LimitsJson.DevicesComparer);
        builder.Property(version => version.ChangedAt);
        builder.Property(version => version.ChangedBy);
        builder.Property(version => version.Reason).HasConversion<string>();
        builder.HasIndex(version => new { version.ChildId, version.Version }).IsUnique();
    }
}
