using Mediator;

namespace GameOver.Devices.Application.Pairing.GetPairingStatus;

/// <summary>Reads the current status of an anonymous pairing request.</summary>
public sealed record GetPairingStatusQuery(Guid PairingId) : IQuery<GetPairingStatusResult>;
