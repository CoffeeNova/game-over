namespace GameOver.Windows.Application.Credentials;

public interface IDeviceCredentials
{
    /// <summary>
    /// Does not commit: the caller calls <see cref="Data.IUnitOfWork.SaveChanges"/> after all changes of the operation.
    /// </summary>
    Task Save(DeviceCredential credential, CancellationToken cancellationToken);

    Task<LoadDeviceCredentialResult> Load(CancellationToken cancellationToken);
}
