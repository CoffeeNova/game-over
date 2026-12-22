namespace GameOver.Families.Contracts.Children;

public interface IChildProfiles
{
    /// <summary>
    /// Whether the family has the child. False also for a family outside the caller's family scope.
    /// </summary>
    Task<bool> Exists(Guid familyId, Guid childId, CancellationToken cancellationToken);
}
