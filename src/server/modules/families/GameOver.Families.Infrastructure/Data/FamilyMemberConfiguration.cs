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
        // The default keeps rows written before the column existed valid. Admin is also the sentinel: EF omits the
        // column for it and the database default supplies the same value, so Owner (the CLR default) is still written.
        builder
            .Property(member => member.Role)
            .HasConversion<string>()
            .HasMaxLength(RoleMaxLength)
            .HasDefaultValue(FamilyRole.Admin)
            .HasSentinel(FamilyRole.Admin);
        builder.HasIndex(member => new { member.FamilyId, member.ParentId }).IsUnique();
        builder.HasIndex(member => member.ParentId);
    }
}
