using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing.Models;

namespace GameOver.Devices.Application.Pairing.GetPairingStatus;

public union GetPairingStatusResult(PairingStatusModel, NotFoundError);
