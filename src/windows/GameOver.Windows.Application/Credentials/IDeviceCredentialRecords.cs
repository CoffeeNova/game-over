namespace GameOver.Windows.Application.Credentials;

public interface IDeviceCredentialRecords
{
    Task<byte[]?> Read(CancellationToken cancellationToken);

    Task Write(byte[] protectedKey, CancellationToken cancellationToken);
}
