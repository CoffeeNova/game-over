namespace GameOver.Policies.Application.Limits.ResetUnlinkedDevice;

internal interface IUnlinkedDeviceReset
{
    Task Reset(Guid familyId, Guid childId, Guid deviceId, CancellationToken cancellationToken);
}
