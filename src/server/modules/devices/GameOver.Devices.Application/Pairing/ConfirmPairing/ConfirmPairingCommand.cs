using Mediator;

namespace GameOver.Devices.Application.Pairing.ConfirmPairing;

public sealed record ConfirmPairingCommand(Guid FamilyId, string UserCode, string DeviceName)
    : ICommand<ConfirmPairingResult>
{
    public override string ToString() => $"{nameof(ConfirmPairingCommand)} {FamilyId}";
}
