using Ardalis.Specification;
using GameOver.Devices.Domain.Pairing;

namespace GameOver.Devices.Application.Pairing.StartPairing;

internal sealed class PairingsWithUserCode : Specification<PairingRequest>
{
    public PairingsWithUserCode(UserCode code)
    {
        var value = code.Value;
        Query.Where(pairing => pairing.UserCode == value);
    }
}
