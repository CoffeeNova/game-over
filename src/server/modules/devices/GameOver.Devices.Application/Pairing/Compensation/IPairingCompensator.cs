namespace GameOver.Devices.Application.Pairing.Compensation;

public interface IPairingCompensator
{
    ValueTask<PairingCompensationResult> ForRequest(Guid pairingId, CancellationToken cancellationToken);

    ValueTask<PairingCompensationResult> ForCleanup(Guid pairingId, CancellationToken cancellationToken);
}

public union PairingCompensationResult(
    PairingCompensationFinished,
    PairingCompensationBusy,
    PairingCompensationUnavailable
);

public sealed record PairingCompensationFinished;

public sealed record PairingCompensationBusy;

public sealed record PairingCompensationUnavailable;
