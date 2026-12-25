using GameOver.Windows.Domain.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Windows.Infrastructure.Time;

internal sealed class ClockStateConfiguration : IEntityTypeConfiguration<ClockState>
{
    public void Configure(EntityTypeBuilder<ClockState> builder)
    {
        builder.ToTable("clock_state");
        builder.Property(state => state.Id).ValueGeneratedNever();
        // Accounting and sync run in separate scopes, so they only ever update this row and never both insert it.
        builder.HasData(new ClockState());
    }
}
