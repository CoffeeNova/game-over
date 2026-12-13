using GameOver.Identity.Domain.Devices;

namespace GameOver.Identity.Application.Devices.Models;

public sealed record RegisteredDevice(Guid DeviceId, Guid FamilyId, DeviceIdentityStatus Status);
