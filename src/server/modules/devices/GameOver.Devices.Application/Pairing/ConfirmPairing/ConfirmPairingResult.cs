using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Devices.Models;

namespace GameOver.Devices.Application.Pairing.ConfirmPairing;

public union ConfirmPairingResult(
    DeviceModel,
    PairingCodeError,
    PairingCompletionFailedError,
    ValidationError,
    NotFoundError
);
