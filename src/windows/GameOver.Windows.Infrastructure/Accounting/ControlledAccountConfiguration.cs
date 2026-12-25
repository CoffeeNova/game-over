using GameOver.Windows.Domain.Accounting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Windows.Infrastructure.Accounting;

internal sealed class ControlledAccountConfiguration : IEntityTypeConfiguration<ControlledAccount>
{
    public void Configure(EntityTypeBuilder<ControlledAccount> builder)
    {
        builder.ToTable("controlled_accounts");
        builder.Property(account => account.Id).ValueGeneratedNever();
        builder.HasIndex(account => account.Sid).IsUnique();
    }
}
