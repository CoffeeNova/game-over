using GameOver.BuildingBlocks.Domain;

namespace GameOver.Devices.Domain.Accounts;

// The account no longer belongs to ChildId, whether it now belongs to another child or to none.
public sealed record AccountUnmappedDomainEvent(Guid FamilyId, Guid DeviceId, Guid ChildId) : IDomainEvent;
