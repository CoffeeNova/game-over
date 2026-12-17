using Mediator;

namespace GameOver.Devices.Application.Pairing.GetPairingStatus;

public sealed record GetPairingStatusQuery(Guid PairingId) : IQuery<GetPairingStatusResult>;
