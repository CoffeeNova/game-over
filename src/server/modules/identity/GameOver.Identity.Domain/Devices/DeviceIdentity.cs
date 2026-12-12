using GameOver.BuildingBlocks.Domain;

namespace GameOver.Identity.Domain.Devices;

// A PC's machine identity at the identity provider (ADR-0024). The ID is our device ID. The public key is kept so a
// provider switch can re-create the identity without pairing the PC again.
public sealed class DeviceIdentity : AggregateRoot
{
    private DeviceIdentity() { }

    public Guid FamilyId { get; private set; }

    public string PublicKey { get; private set; } = string.Empty;

    public string Issuer { get; private set; } = string.Empty;

    public string Subject { get; private set; } = string.Empty;

    public string KeyId { get; private set; } = string.Empty;

    public DeviceIdentityStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? DeactivatedAt { get; private set; }

    public static DeviceIdentity Create(
        Guid deviceId,
        Guid familyId,
        DevicePublicKey publicKey,
        MachineAccount account,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(publicKey);
        ArgumentNullException.ThrowIfNull(account);
        return new()
        {
            Id = deviceId,
            FamilyId = familyId,
            PublicKey = publicKey.Pem,
            Issuer = account.Issuer,
            Subject = account.Subject,
            KeyId = account.KeyId,
            Status = DeviceIdentityStatus.Active,
            CreatedAt = now,
        };
    }

    public bool IsActive => Status == DeviceIdentityStatus.Active;

    public bool Matches(Guid familyId, DevicePublicKey publicKey)
    {
        ArgumentNullException.ThrowIfNull(publicKey);
        return FamilyId == familyId && string.Equals(PublicKey, publicKey.Pem, StringComparison.Ordinal);
    }

    public void Deactivate(DateTimeOffset now)
    {
        if (!IsActive)
            return;

        Status = DeviceIdentityStatus.Deactivated;
        DeactivatedAt = now;
    }

    public override string ToString() => $"{nameof(DeviceIdentity)} {Id}";
}

public enum DeviceIdentityStatus
{
    Active,
    Deactivated,
}

public sealed record MachineAccount(string Issuer, string Subject, string KeyId)
{
    public override string ToString() => nameof(MachineAccount);
}
