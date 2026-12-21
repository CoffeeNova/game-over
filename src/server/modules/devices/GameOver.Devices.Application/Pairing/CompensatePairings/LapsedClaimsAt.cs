using Ardalis.Specification;
using GameOver.Devices.Domain.Pairing;

namespace GameOver.Devices.Application.Pairing.CompensatePairings;

internal sealed class LapsedClaimsAt : Specification<PairingRequest, Guid>
{
    public LapsedClaimsAt(DateTimeOffset now, int batchSize)
    {
        var cutoff = now - PairingRequest.CompletionWindow;
        Query
            .Where(pairing =>
                pairing.ConfirmedAt != null
                && pairing.CompletedAt == null
                && pairing.AbandonedAt == null
                && pairing.ConfirmedAt <= cutoff
            )
            .OrderBy(pairing => pairing.Id)
            .Take(batchSize);
        Query.Select(pairing => pairing.Id);
    }
}
