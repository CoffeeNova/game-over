namespace GameOver.BuildingBlocks.Domain;

public abstract class Entity
{
    protected Entity()
    {
             Id = Guid.CreateVersion7();
    }

    public Guid Id { get; protected init; }
}
