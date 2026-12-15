using GameOver.BuildingBlocks.Contracts;

namespace GameOver.Families.Contracts.Children;

public sealed record ChildProfileRemoved(Guid FamilyId, Guid ChildId) : IIntegrationEvent;
