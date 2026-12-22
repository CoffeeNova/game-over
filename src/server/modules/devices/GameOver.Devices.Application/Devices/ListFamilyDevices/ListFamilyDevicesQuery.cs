using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Devices.Models;
using Mediator;

namespace GameOver.Devices.Application.Devices.ListFamilyDevices;

public sealed record ListFamilyDevicesQuery(Guid FamilyId) : IQuery<ListFamilyDevicesResult>;

public sealed record FamilyDevicesModel(IReadOnlyList<DeviceModel> Devices);

public union ListFamilyDevicesResult(FamilyDevicesModel, NotFoundError);
