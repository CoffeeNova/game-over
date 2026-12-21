using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.Devices.Application.Pairing;

// Saves the pending pairing changes in the module's unit of work. After any failed save the change tracker is empty, so
// callers reload the pairing instead of reusing an instance.
public interface IPairingCommits
{
    Task<PairingCommitResult> Commit(CancellationToken cancellationToken);
}

public sealed record PairingCommitted;

public sealed record PairingConflictError : IError;

public union PairingCommitResult(PairingCommitted, PairingConflictError);
