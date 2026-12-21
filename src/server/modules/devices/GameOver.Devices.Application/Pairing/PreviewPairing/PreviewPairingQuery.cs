using Mediator;

namespace GameOver.Devices.Application.Pairing.PreviewPairing;

public sealed record PreviewPairingQuery(Guid FamilyId, string UserCode) : IQuery<PreviewPairingResult>
{
    public override string ToString() => $"{nameof(PreviewPairingQuery)} {FamilyId}";
}
