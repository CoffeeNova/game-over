using Ardalis.Specification;
using GameOver.Devices.Domain.Pairing;

namespace GameOver.Devices.Application.Pairing.CompensatePairings;

internal sealed class AbandonedPairingsToRelease : Specification<PairingRequest, Guid>
{
    public AbandonedPairingsToRelease(DateTimeOffset now, Guid afterId, int batchSize)
    {
        Query
            .Where(CompensationQueues.IdentitiesToRelease(now))
            .Where(pairing => pairing.Id > afterId)
            .OrderBy(pairing => pairing.Id)
            .Take(batchSize);
        Query.Select(pairing => pairing.Id);
    }
}
