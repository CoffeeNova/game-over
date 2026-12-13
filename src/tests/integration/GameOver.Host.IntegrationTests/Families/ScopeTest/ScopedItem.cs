using GameOver.BuildingBlocks.Domain;

namespace GameOver.Host.IntegrationTests.Families.ScopeTest;

internal sealed class ScopedItem : AggregateRoot, IAuditable, IFamilyOwned
{
    private ScopedItem(Guid familyId) => FamilyId = familyId;

    public Guid FamilyId { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : Set by AuditInterceptor through EF Core.
    public DateTimeOffset CreatedAt { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : Set by AuditInterceptor through EF Core.
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ScopedItem Create(Guid familyId) => new(familyId);
}

internal sealed record ScopedItemResponse(Guid Id, Guid FamilyId);
