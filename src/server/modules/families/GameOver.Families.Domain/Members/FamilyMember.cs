using GameOver.BuildingBlocks.Domain;

namespace GameOver.Families.Domain.Members;

public sealed class FamilyMember : AggregateRoot, IFamilyOwned, IAuditable
{
    private FamilyMember() { }

    public Guid FamilyId { get; private set; }

    public Guid ParentId { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : written by AuditInterceptor through EF Core
    public DateTimeOffset CreatedAt { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : written by AuditInterceptor through EF Core
    public DateTimeOffset UpdatedAt { get; private set; }

    public static FamilyMember Create(Guid familyId, Guid parentId) =>
        new() { FamilyId = familyId, ParentId = parentId };
}
