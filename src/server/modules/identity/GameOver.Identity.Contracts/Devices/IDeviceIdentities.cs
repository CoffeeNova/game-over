namespace GameOver.Identity.Contracts.Devices;

// The identity of a paired PC at the identity provider (ADR-0024). Calls write in the Identity module only and commit
// on their own, so a caller that also writes elsewhere designs the order and compensation (E04-F01-S02).
public interface IDeviceIdentities
{
    // Idempotent per device ID: a repeated call with the same family and key returns the existing identity.
    Task<CreateDeviceIdentityResult> Create(CreateDeviceIdentityRequest request, CancellationToken cancellationToken);

    // Returns only active identities.
    Task<FindDeviceIdentityResult> Find(Guid deviceId, CancellationToken cancellationToken);

    // Idempotent. Also deactivates a machine identity left behind by a create that failed before it was stored.
    Task<DeactivateDeviceIdentityResult> Deactivate(Guid deviceId, CancellationToken cancellationToken);
}
