using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.Devices.Application.Pairing.ConfirmPairing;

public sealed record PairingCompletionFailedError(int RemainingAttempts) : IError;
