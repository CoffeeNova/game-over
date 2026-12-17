using System.Diagnostics;
using GameOver.Devices.Domain.Pairing;
using PairingAggregate = GameOver.Devices.Domain.Pairing.Pairing;

namespace GameOver.Devices.Application.Pairing.Compensation;

internal static class PairingCompensationState
{
    public static PairingCompensationReadResult Read(PairingAggregate? pairing, DateTimeOffset now)
    {
        if (pairing is null)
            return new PairingNotFound();

        return pairing.StateAt(now) switch
        {
            PairingState.Pending or PairingState.Expired => new PairingNotClaimed(),
            PairingState.Provisioning => new PairingStillProvisioning(),
            PairingState.Completed => new PairingAlreadyCompleted(),
            PairingState.Failed when pairing.RevokedAt.HasValue => new PairingAlreadyRevoked(),
            PairingState.Failed => new PairingFailedForCompensation(pairing.DeviceId ?? throw new UnreachableException()),
            _ => throw new UnreachableException(),
        };
    }
}
