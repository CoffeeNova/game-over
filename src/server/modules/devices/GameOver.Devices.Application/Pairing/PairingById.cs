using Ardalis.Specification;
using PairingAggregate = GameOver.Devices.Domain.Pairing.Pairing;

namespace GameOver.Devices.Application.Pairing;

internal sealed class PairingById : Specification<PairingAggregate>
{
    public PairingById(Guid pairingId) => Query.Where(pairing => pairing.Id == pairingId);
}
