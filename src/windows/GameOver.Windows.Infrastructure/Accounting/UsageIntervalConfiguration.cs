using GameOver.Windows.Domain.Accounting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Windows.Infrastructure.Accounting;

internal sealed class UsageIntervalConfiguration : IEntityTypeConfiguration<UsageInterval>
{
    public void Configure(EntityTypeBuilder<UsageInterval> builder)
    {
        builder.ToTable("usage_intervals");
        builder.Property(interval => interval.Id).ValueGeneratedNever();
        builder.HasIndex(interval => interval.IsClosed).HasFilter("NOT is_closed");
        builder.HasIndex(interval => interval.Sid);
        builder.HasIndex(interval => interval.ProvisionalRun);
    }
}
