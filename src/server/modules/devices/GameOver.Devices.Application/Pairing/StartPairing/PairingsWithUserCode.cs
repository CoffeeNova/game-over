using Ardalis.Specification;
using GameOver.Devices.Domain.Pairing;
using PairingAggregate = GameOver.Devices.Domain.Pairing.Pairing;

namespace GameOver.Devices.Application.Pairing.StartPairing;

internal sealed class PairingsWithUserCode : Specification<PairingAggregate>
{
    public PairingsWithUserCode(UserCode code)
    {
        var value = code.Value;
        Query.Where(pairing => pairing.UserCode == value);
    }
}
