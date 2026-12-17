using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Devices.Models;
using Mediator;

namespace GameOver.Devices.Application.Devices.GetCurrentDevice;

public sealed record GetCurrentDeviceQuery : IQuery<GetCurrentDeviceResult>;

public union GetCurrentDeviceResult(DeviceModel, NotFoundError);
