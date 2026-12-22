using GameOver.Windows.Domain.Credentials;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Windows.Infrastructure.Data;

internal sealed class StoredDeviceCredentialConfiguration : IEntityTypeConfiguration<StoredDeviceCredential>
{
    public void Configure(EntityTypeBuilder<StoredDeviceCredential> builder)
    {
        builder.ToTable("device_credentials");
        builder.Property(credential => credential.Id).ValueGeneratedNever();
    }
}
