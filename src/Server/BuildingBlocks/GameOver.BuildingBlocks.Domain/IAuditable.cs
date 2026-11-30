namespace GameOver.BuildingBlocks.Domain;

/// <summary>
/// Entities with audit timestamps. Values are set by the persistence layer on save, not by domain code.
/// </summary>
public interface IAuditable
{
    DateTimeOffset CreatedAt { get; }

    DateTimeOffset UpdatedAt { get; }
}
