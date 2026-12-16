using GameOver.BuildingBlocks.Application.Callers;

namespace GameOver.Devices.Application.Callers;

public static class DeviceCallerContextExtensions
{
    extension(ICallerContext caller)
    {
        /// <summary>Gets the device ID, or throws when the caller is not a device.</summary>
        public Guid RequiredDeviceId =>
            caller.Caller is DeviceCaller device
                ? device.DeviceId
                : throw new InvalidOperationException("A device caller is required.");
    }
}
