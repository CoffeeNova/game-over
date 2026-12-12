using GameOver.Identity.Domain.Devices;

namespace GameOver.Identity.Application.IdentityProvider;

// Machine identities of PCs at the identity provider. The provider is the record of a half-finished create, so every
// step is safe to repeat: the device ID finds the machine user again.
public interface IMachineIdentities
{
    Task<MachineUser?> FindMachineUser(Guid deviceId, CancellationToken cancellationToken);

    // Creates the machine user with the family already set; returns its subject.
    Task<string> CreateMachineUser(Guid deviceId, Guid familyId, CancellationToken cancellationToken);

    Task SetFamily(string subject, Guid familyId, CancellationToken cancellationToken);

    // Leaves the given key as the only key of the machine user; returns its key ID.
    Task<string> ReplaceKey(string subject, DevicePublicKey publicKey, CancellationToken cancellationToken);

    Task Deactivate(string subject, CancellationToken cancellationToken);

    Task<MachineSignIn> GetSignIn(CancellationToken cancellationToken);
}

public sealed record MachineUser(string Subject, bool IsActive)
{
    public override string ToString() => nameof(MachineUser);
}

public sealed record MachineSignIn(Uri TokenEndpoint, string AssertionAudience, IReadOnlyList<string> Scopes);
