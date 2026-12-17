using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Pairing.Models;

namespace GameOver.Devices.Application.Pairing.GetPairingStatus;

/// <summary>Distinguishes an unknown pairing request from a known request that has expired.</summary>
public union GetPairingStatusResult(PairingStatusModel, PairingProvisioningOverdue, NotFoundError);
