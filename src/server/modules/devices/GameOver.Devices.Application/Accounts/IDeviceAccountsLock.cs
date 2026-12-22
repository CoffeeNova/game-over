namespace GameOver.Devices.Application.Accounts;

public interface IDeviceAccountsLock
{
    Task Acquire(Guid deviceId, CancellationToken cancellationToken);
}
