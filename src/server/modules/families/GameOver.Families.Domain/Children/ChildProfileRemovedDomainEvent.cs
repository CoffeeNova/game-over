using GameOver.BuildingBlocks.Domain;

namespace GameOver.Families.Domain.Children;

public sealed record ChildProfileRemovedDomainEvent(Guid FamilyId, Guid ChildId) : IDomainEvent, IFamilyOwned;
