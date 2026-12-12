using GameOver.Identity.Contracts.Devices;
using Mediator;

namespace GameOver.Identity.Application.Devices.FindDeviceIdentity;

public sealed record FindDeviceIdentityQuery(Guid DeviceId) : IQuery<FindDeviceIdentityResult>;
