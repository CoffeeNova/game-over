namespace GameOver.Identity.Application.Devices;

public interface IDeviceIdentityLock
{
    Task Acquire(Guid deviceId, CancellationToken cancellationToken);
}
