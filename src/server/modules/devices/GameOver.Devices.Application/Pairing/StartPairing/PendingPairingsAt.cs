using Ardalis.Specification;
using GameOver.Devices.Domain.Pairing;

namespace GameOver.Devices.Application.Pairing.StartPairing;

internal sealed class PendingPairingsAt : Specification<PairingRequest>
{
    public PendingPairingsAt(DateTimeOffset now) =>
        Query.Where(pairing => pairing.ConfirmedAt == null && pairing.ExpiresAt > now);
}
