using Ardalis.Specification;
using GameOver.Devices.Domain.Pairing;

namespace GameOver.Devices.Application.Pairing.CompensatePairings;

internal sealed class AbandonedPairingsByAge : Specification<PairingRequest, DateTimeOffset?>
{
    public AbandonedPairingsByAge(DateTimeOffset now)
    {
        Query.Where(CompensationQueues.IdentitiesToRelease(now)).OrderBy(pairing => pairing.AbandonedAt);
        Query.Select(pairing => pairing.AbandonedAt);
    }
}
