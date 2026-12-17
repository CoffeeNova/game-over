using System.Diagnostics;

namespace GameOver.Devices.Application.Pairing.Compensation;

internal sealed class PairingCompensator : IPairingCompensator
{
    private readonly IPairingCompensationAttempts _attempts;
    private readonly IPairingIdentityRevoker _revoker;

    public PairingCompensator(IPairingCompensationAttempts attempts, IPairingIdentityRevoker revoker)
    {
        _attempts = attempts;
        _revoker = revoker;
    }

    public ValueTask<PairingCompensationResult> ForRequest(Guid pairingId, CancellationToken cancellationToken) =>
        Run(pairingId, _attempts.Abandon, _revoker.Revoke, _attempts.MarkRevoked, cancellationToken);

    public ValueTask<PairingCompensationResult> ForCleanup(Guid pairingId, CancellationToken cancellationToken) =>
        Run(pairingId, _attempts.TryAbandon, _revoker.TryRevoke, _attempts.TryMarkRevoked, cancellationToken);

    private async ValueTask<PairingCompensationResult> Run(
        Guid pairingId,
        Func<Guid, CancellationToken, ValueTask<PairingAbandonmentResult>> abandon,
        Func<Guid, CancellationToken, ValueTask<PairingIdentityRevocationResult>> revoke,
        Func<Guid, CancellationToken, ValueTask<PairingRevocationRecordingResult>> markRevoked,
        CancellationToken cancellationToken
    )
    {
        var result = await abandon(pairingId, cancellationToken);
        if (result is PairingAbandonmentConflict)
            return await ResolveConflict(pairingId, revoke, markRevoked, cancellationToken);
        return result switch
        {
            PairingFailedForCompensation failed => await Revoke(
                pairingId, failed.DeviceId, revoke, markRevoked, cancellationToken
            ),
            PairingAlreadyCompleted or PairingAlreadyRevoked => new PairingCompensationFinished(),
            PairingAbandonmentBusy => new PairingCompensationBusy(),
            PairingNotClaimed or PairingNotFound or PairingStillProvisioning or PairingAbandonmentTimedOut =>
                new PairingCompensationUnavailable(),
            PairingAbandonmentConflict or null => throw new UnreachableException(),
        };
    }

    private async ValueTask<PairingCompensationResult> ResolveConflict(
        Guid pairingId,
        Func<Guid, CancellationToken, ValueTask<PairingIdentityRevocationResult>> revoke,
        Func<Guid, CancellationToken, ValueTask<PairingRevocationRecordingResult>> markRevoked,
        CancellationToken cancellationToken
    )
    {
        var state = await _attempts.Read(pairingId, cancellationToken);
        return state switch
        {
            PairingFailedForCompensation failed => await Revoke(
                pairingId, failed.DeviceId, revoke, markRevoked, cancellationToken
            ),
            PairingAlreadyCompleted or PairingAlreadyRevoked => new PairingCompensationFinished(),
            PairingNotClaimed or PairingNotFound or PairingStillProvisioning => new PairingCompensationUnavailable(),
            null => throw new UnreachableException(),
        };
    }

    private static async ValueTask<PairingCompensationResult> Revoke(
        Guid pairingId,
        Guid deviceId,
        Func<Guid, CancellationToken, ValueTask<PairingIdentityRevocationResult>> revoke,
        Func<Guid, CancellationToken, ValueTask<PairingRevocationRecordingResult>> markRevoked,
        CancellationToken cancellationToken
    )
    {
        var result = await revoke(deviceId, cancellationToken);
        if (result is PairingIdentityBusy)
            return new PairingCompensationBusy();
        if (result is not PairingIdentityRevoked)
            throw new UnreachableException();

        var recorded = await markRevoked(pairingId, cancellationToken);
        return recorded switch
        {
            PairingRevocationRecorded => new PairingCompensationFinished(),
            PairingRevocationRecordingConflict => new PairingCompensationUnavailable(),
            PairingRevocationRecordingBusy => new PairingCompensationBusy(),
            null => throw new UnreachableException(),
        };
    }
}
