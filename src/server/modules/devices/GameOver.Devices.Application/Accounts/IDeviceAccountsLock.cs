namespace GameOver.Devices.Application.Accounts;

public interface IDeviceAccountsLock
{
    /// <summary>Holds the lock of the device's accounts until the module's unit of work commits or is disposed.</summary>
    Task Acquire(Guid deviceId, CancellationToken cancellationToken);
}
