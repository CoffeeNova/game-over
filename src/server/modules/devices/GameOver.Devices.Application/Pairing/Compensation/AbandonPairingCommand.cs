using Mediator;

namespace GameOver.Devices.Application.Pairing.Compensation;

public enum PairingAbandonmentPolicy
{
    AnyProvisioning,
    OverdueOnly,
}

public sealed record AbandonPairingCommand(Guid PairingId, PairingAbandonmentPolicy Policy)
    : ICommand<PairingAbandonmentResult>;
