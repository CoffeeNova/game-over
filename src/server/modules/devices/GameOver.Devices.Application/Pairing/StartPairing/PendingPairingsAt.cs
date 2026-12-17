using Ardalis.Specification;
using PairingAggregate = GameOver.Devices.Domain.Pairing.Pairing;

namespace GameOver.Devices.Application.Pairing.StartPairing;

internal sealed class PendingPairingsAt : Specification<PairingAggregate>
{
    public PendingPairingsAt(DateTimeOffset now) =>
        Query.Where(pairing => pairing.ClaimedAt == null && pairing.ExpiresAt > now);
}
