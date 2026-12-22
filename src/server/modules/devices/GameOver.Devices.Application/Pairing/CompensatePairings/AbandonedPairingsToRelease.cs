using Ardalis.Specification;
using GameOver.Devices.Domain.Pairing;

namespace GameOver.Devices.Application.Pairing.CompensatePairings;

internal sealed class AbandonedPairingsToRelease : Specification<PairingRequest, Guid>
{
    public AbandonedPairingsToRelease(DateTimeOffset now, int batchSize)
    {
        var cutoff = now - PairingRequest.CompletionWindow;
        Query
            .Where(pairing =>
                pairing.AbandonedAt != null && pairing.IdentityReleasedAt == null && pairing.AbandonedAt <= cutoff
            )
            .OrderBy(pairing => pairing.Id)
            .Take(batchSize);
        Query.Select(pairing => pairing.Id);
    }
}
