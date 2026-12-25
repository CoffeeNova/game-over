using GameOver.BuildingBlocks.Contracts;

namespace GameOver.Devices.Contracts.Accounts;

public sealed record ChildAccountUnmapped(Guid FamilyId, Guid DeviceId, Guid ChildId) : IIntegrationEvent;
