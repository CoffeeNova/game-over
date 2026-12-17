using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing.Models;

namespace GameOver.Devices.Application.Pairing.StartPairing;

public union StartPairingResult(PairingStartedModel, ValidationError, PairingCapacityError);
