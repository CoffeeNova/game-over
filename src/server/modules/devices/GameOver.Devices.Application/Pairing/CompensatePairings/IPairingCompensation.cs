namespace GameOver.Devices.Application.Pairing.CompensatePairings;

// Public because the cleanup job in Infrastructure calls it; only Application may use the Identity contracts.
public interface IPairingCompensation
{
    // Abandons lapsed claims, then releases the identities of abandoned pairings. Idempotent.
    Task Run(CancellationToken cancellationToken);
}
