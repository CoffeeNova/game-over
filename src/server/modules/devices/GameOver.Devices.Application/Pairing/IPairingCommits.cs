using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.Devices.Application.Pairing;

// After a failed commit, loaded pairings are stale: reload them before deciding again.
public interface IPairingCommits
{
    Task<PairingCommitResult> Commit(CancellationToken cancellationToken);
}

public sealed record PairingCommitted;

public sealed record PairingConflictError : IError;

public union PairingCommitResult(PairingCommitted, PairingConflictError);
