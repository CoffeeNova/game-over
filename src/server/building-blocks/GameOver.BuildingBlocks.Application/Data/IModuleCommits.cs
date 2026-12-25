using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.BuildingBlocks.Application.Data;

/// <summary>
/// Commits the changes of one module like <see cref="IUnitOfWork"/>, for code that handles a lost race itself.
/// After a failed commit, loaded aggregates are stale: reload them before deciding again.
/// Registered as a keyed service; the key is the module's Application assembly name.
/// </summary>
public interface IModuleCommits
{
    Task<CommitResult> Commit(CancellationToken cancellationToken);
}

public sealed record ChangesCommitted;

public union CommitResult(ChangesCommitted, ConflictError);
