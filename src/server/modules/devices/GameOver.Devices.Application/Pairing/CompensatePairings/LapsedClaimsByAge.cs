using Ardalis.Specification;
using GameOver.Devices.Domain.Pairing;

namespace GameOver.Devices.Application.Pairing.CompensatePairings;

internal sealed class LapsedClaimsByAge : Specification<PairingRequest, DateTimeOffset?>
{
    public LapsedClaimsByAge(DateTimeOffset now)
    {
        Query.Where(CompensationQueues.LapsedClaims(now)).OrderBy(pairing => pairing.ConfirmedAt);
        Query.Select(pairing => pairing.ConfirmedAt);
    }
}
