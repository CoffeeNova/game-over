namespace GameOver.Devices.Contracts.Accounts;

public interface IChildDevices
{
    /// <summary>
    /// IDs of the PCs with an account mapped to the child, ordered. Includes accounts currently removed from the PC.
    /// </summary>
    Task<IReadOnlyList<Guid>> List(Guid familyId, Guid childId, CancellationToken cancellationToken);
}
