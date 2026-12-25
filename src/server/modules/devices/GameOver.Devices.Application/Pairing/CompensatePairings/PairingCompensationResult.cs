using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.Devices.Application.Pairing.CompensatePairings;

public sealed record PairingsCompensated;

public sealed record PairingCompensationError(int FailedRows) : IError;

public union PairingCompensationResult(PairingsCompensated, PairingCompensationError);
