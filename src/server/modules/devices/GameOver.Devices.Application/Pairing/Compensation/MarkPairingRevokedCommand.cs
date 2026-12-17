using Mediator;

namespace GameOver.Devices.Application.Pairing.Compensation;

public sealed record MarkPairingRevokedCommand(Guid PairingId) : ICommand<PairingRevocationRecordingResult>;
