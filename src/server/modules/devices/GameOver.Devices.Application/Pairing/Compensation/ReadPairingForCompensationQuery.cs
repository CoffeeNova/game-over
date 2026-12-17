using Mediator;

namespace GameOver.Devices.Application.Pairing.Compensation;

public sealed record ReadPairingForCompensationQuery(Guid PairingId) : IQuery<PairingCompensationReadResult>;
