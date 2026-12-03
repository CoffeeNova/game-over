namespace GameOver.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Applies the pending migrations of one module's database schema. Run only by the host's <c>migrate</c> command,
/// never at API startup.
/// </summary>
public interface IModuleMigrator
{
    string Schema { get; }

    Task Migrate(CancellationToken cancellationToken);
}
