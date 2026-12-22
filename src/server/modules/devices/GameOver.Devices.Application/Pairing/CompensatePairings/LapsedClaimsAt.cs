using Ardalis.Specification;
using GameOver.Devices.Domain.Pairing;

namespace GameOver.Devices.Application.Pairing.CompensatePairings;

internal sealed class LapsedClaimsAt : Specification<PairingRequest, Guid>
{
    public LapsedClaimsAt(DateTimeOffset now, Guid afterId, int batchSize)
    {
        Query
            .Where(CompensationQueues.LapsedClaims(now))
            .Where(pairing => pairing.Id > afterId)
            .OrderBy(pairing => pairing.Id)
            .Take(batchSize);
        Query.Select(pairing => pairing.Id);
    }
}
