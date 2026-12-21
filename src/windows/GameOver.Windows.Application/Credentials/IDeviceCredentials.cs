namespace GameOver.Windows.Application.Credentials;

public interface IDeviceCredentials
{
    Task Save(DeviceCredential credential, CancellationToken cancellationToken);

    Task<LoadDeviceCredentialResult> Load(CancellationToken cancellationToken);
}
