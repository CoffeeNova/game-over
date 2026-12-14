using GameOver.Families.Domain.Families;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GameOver.Families.Infrastructure.Data;

internal sealed class FamilyMemberConfiguration : IEntityTypeConfiguration<FamilyMember>
{
    private const int RoleMaxLength = 16;

    public void Configure(EntityTypeBuilder<FamilyMember> builder)
    {
        builder.ToTable("family_members");
        builder.HasKey(member => member.Id);
        builder.Property(member => member.Id).ValueGeneratedNever();
        // The default keeps rows written before the column existed valid; ValueGeneratedNever makes EF send the
        // actual value on every insert instead of relying on it for Admin rows.
        builder
            .Property(member => member.Role)
            .HasConversion<string>()
            .HasMaxLength(RoleMaxLength)
            .HasDefaultValue(FamilyRole.Admin)
            .ValueGeneratedNever();
        builder.HasIndex(member => new { member.FamilyId, member.ParentId }).IsUnique();
        builder.HasIndex(member => member.ParentId);
    }
}
