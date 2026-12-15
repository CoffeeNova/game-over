using GameOver.Families.Domain.Children;
using GameOver.Families.Domain.Families;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Families.Infrastructure.Data;

internal sealed class ChildProfileConfiguration : IEntityTypeConfiguration<ChildProfile>
{
    public void Configure(EntityTypeBuilder<ChildProfile> builder)
    {
        builder.ToTable("child_profiles");
        builder.HasKey(child => child.Id);
        builder.Property(child => child.Id).ValueGeneratedNever();
        builder.Ignore(child => child.DomainEvents);
        builder.Property(child => child.DisplayName).HasMaxLength(ChildProfile.DisplayNameMaxLength);
        builder.Property(child => child.Avatar).HasMaxLength(ChildProfile.AvatarMaxLength);
        builder.HasOne<Family>().WithMany().HasForeignKey(child => child.FamilyId).OnDelete(DeleteBehavior.Cascade);
    }
}
