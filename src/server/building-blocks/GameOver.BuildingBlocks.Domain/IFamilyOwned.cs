namespace GameOver.BuildingBlocks.Domain;

/// <summary>
/// Rows that belong to one family. The persistence layer filters them to the caller's families.
/// </summary>
public interface IFamilyOwned
{
    Guid FamilyId { get; }
}
