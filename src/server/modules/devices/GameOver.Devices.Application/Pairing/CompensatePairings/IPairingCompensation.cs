namespace GameOver.Devices.Application.Pairing.CompensatePairings;

public interface IPairingCompensation
{
    // Abandons lapsed claims, then releases the identities of abandoned pairings. Idempotent.
    Task<PairingCompensationResult> Run(CancellationToken cancellationToken);
}
