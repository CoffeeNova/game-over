namespace GameOver.BuildingBlocks.Infrastructure.Jobs;

/// <summary>
/// Deletes the data of one module that has outlived its retention period. Public because the host's <c>cleanup</c>
/// command runs every module's job without referencing module internals, like <c>IModuleMigrator</c> for migrations.
/// Run only by that command in a scheduled container job, never inside the API process. A job must be idempotent:
/// overlapping runs are harmless.
/// </summary>
public interface ICleanupJob
{
    string Name { get; }

    Task<CleanupJobResult> Run(CancellationToken cancellationToken);
}
