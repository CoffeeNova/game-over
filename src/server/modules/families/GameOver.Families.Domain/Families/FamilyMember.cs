using GameOver.BuildingBlocks.Domain;

namespace GameOver.Families.Domain.Families;

public sealed class FamilyMember : Entity, IFamilyOwned, IAuditable
{
    private FamilyMember() { }

    public Guid FamilyId { get; private set; }

    public Guid ParentId { get; private set; }

    public FamilyRole Role { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : written by AuditInterceptor through EF Core
    public DateTimeOffset CreatedAt { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : written by AuditInterceptor through EF Core
    public DateTimeOffset UpdatedAt { get; private set; }

    internal static FamilyMember Create(Guid familyId, Guid parentId, FamilyRole role) =>
        new()
        {
            FamilyId = familyId,
            ParentId = parentId,
            Role = role,
        };
}
