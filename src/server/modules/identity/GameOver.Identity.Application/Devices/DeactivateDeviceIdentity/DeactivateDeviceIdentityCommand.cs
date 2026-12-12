using GameOver.Identity.Contracts.Devices;
using Mediator;

namespace GameOver.Identity.Application.Devices.DeactivateDeviceIdentity;

public sealed record DeactivateDeviceIdentityCommand(Guid DeviceId) : ICommand<DeactivateDeviceIdentityResult>;
