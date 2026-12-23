namespace GameOver.BuildingBlocks.Infrastructure.Jobs;

/// <summary>
/// Scheduled work of one module: deletes data that has outlived its retention period, or repeats failed deliveries of
/// integration events (ADR-0031). Public because the host's <c>cleanup</c> command runs every module's jobs without
/// referencing module internals, like <c>IModuleMigrator</c> for migrations. Run only by that command in a scheduled
/// container job, never inside the API process. A job must be idempotent: overlapping runs are harmless.
/// </summary>
public interface ICleanupJob
{
    string Name { get; }

    Task<CleanupJobResult> Run(CancellationToken cancellationToken);
}
