namespace GameOver.Devices.Application.Pairing.Compensation;

internal interface IPairingIdentityRevoker
{
    ValueTask<PairingIdentityRevocationResult> Revoke(Guid deviceId, CancellationToken cancellationToken);

    ValueTask<PairingIdentityRevocationResult> TryRevoke(Guid deviceId, CancellationToken cancellationToken);
}

internal union PairingIdentityRevocationResult(PairingIdentityRevoked, PairingIdentityBusy);

internal sealed record PairingIdentityRevoked;

internal sealed record PairingIdentityBusy;
