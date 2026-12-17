namespace GameOver.Devices.Application.Pairing.Compensation;

public interface IPairingCompensationAttempts
{
    ValueTask<PairingAbandonmentResult> Abandon(Guid pairingId, CancellationToken cancellationToken);

    ValueTask<PairingAbandonmentResult> TryAbandon(Guid pairingId, CancellationToken cancellationToken);

    ValueTask<PairingCompensationReadResult> Read(Guid pairingId, CancellationToken cancellationToken);

    ValueTask<PairingRevocationRecordingResult> MarkRevoked(Guid pairingId, CancellationToken cancellationToken);

    ValueTask<PairingRevocationRecordingResult> TryMarkRevoked(Guid pairingId, CancellationToken cancellationToken);
}

public union PairingAbandonmentResult(
    PairingFailedForCompensation,
    PairingAlreadyCompleted,
    PairingAlreadyRevoked,
    PairingNotClaimed,
    PairingNotFound,
    PairingStillProvisioning,
    PairingAbandonmentConflict,
    PairingAbandonmentBusy,
    PairingAbandonmentTimedOut
);

public union PairingCompensationReadResult(
    PairingFailedForCompensation,
    PairingAlreadyCompleted,
    PairingAlreadyRevoked,
    PairingNotClaimed,
    PairingNotFound,
    PairingStillProvisioning
);

public sealed record PairingFailedForCompensation(Guid DeviceId);

public sealed record PairingAlreadyCompleted;

public sealed record PairingAlreadyRevoked;

public sealed record PairingNotClaimed;

public sealed record PairingNotFound;

public sealed record PairingAbandonmentConflict;

public sealed record PairingAbandonmentBusy;

public sealed record PairingAbandonmentTimedOut;

public sealed record PairingStillProvisioning;

public union PairingRevocationRecordingResult(
    PairingRevocationRecorded,
    PairingRevocationRecordingConflict,
    PairingRevocationRecordingBusy
);

public sealed record PairingRevocationRecorded;

public sealed record PairingRevocationRecordingConflict;

public sealed record PairingRevocationRecordingBusy;
