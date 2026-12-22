using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing.Models;

namespace GameOver.Devices.Application.Pairing.PreviewPairing;

public union PreviewPairingResult(PairingPreviewModel, PairingCodeError, NotFoundError);
