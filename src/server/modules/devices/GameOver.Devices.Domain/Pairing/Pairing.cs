using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.BuildingBlocks.Domain;
using GameOver.Devices.Domain.Devices;

namespace GameOver.Devices.Domain.Pairing;

public sealed class Pairing : AggregateRoot
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan ProvisioningLifetime = TimeSpan.FromSeconds(60);

    private Pairing(string userCode, string publicKey, string osVersion, string clientVersion, DateTimeOffset startedAt)
    {
        UserCode = userCode;
        PublicKey = publicKey;
        OsVersion = osVersion;
        ClientVersion = clientVersion;
        StartedAt = startedAt;
        ExpiresAt = startedAt + Lifetime;
    }

    public string UserCode { get; private set; }

    public string PublicKey { get; private set; }

    public string OsVersion { get; private set; }

    public string ClientVersion { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public Guid? DeviceId { get; private set; }

    public DateTimeOffset? ClaimedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public DateTimeOffset? FailedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>Starts a pairing using the public key already normalized by Identity.</summary>
    public static PairingStartResult Start(
        UserCode code,
        string normalizedPublicKey,
        string osVersion,
        string clientVersion,
        DateTimeOffset now
    )
    {
        if (code == default)
            return InvalidCode();
        if (ClientVersions.Validate(osVersion, clientVersion) is ValidationError invalid)
            return invalid;

        return new Pairing(code.Value, normalizedPublicKey, osVersion, clientVersion, now.ToUniversalTime());
    }

    /// <summary>A claim remains active after the original pairing expiry.</summary>
    public PairingState StateAt(DateTimeOffset now)
    {
        if (CompletedAt.HasValue)
            return PairingState.Completed;
        if (FailedAt.HasValue)
            return PairingState.Failed;
        if (ClaimedAt.HasValue)
            return PairingState.Provisioning;

        return now < ExpiresAt ? PairingState.Pending : PairingState.Expired;
    }

    /// <summary>Claims a pending pairing once; expired or previously claimed pairings are unavailable.</summary>
    public PairingTransitionResult Claim(Guid deviceId, DateTimeOffset now)
    {
        if (StateAt(now) is not PairingState.Pending)
            return new PairingUnavailableError();

        DeviceId = deviceId;
        ClaimedAt = now.ToUniversalTime();
        return this;
    }

    public PairingTransitionResult Complete(DateTimeOffset now)
    {
        if (StateAt(now) is not PairingState.Provisioning)
            return new PairingUnavailableError();

        CompletedAt = now.ToUniversalTime();
        return this;
    }

    public PairingTransitionResult Abandon(DateTimeOffset now)
    {
        if (StateAt(now) is not PairingState.Provisioning)
            return new PairingUnavailableError();

        FailedAt = now.ToUniversalTime();
        return this;
    }

    public PairingTransitionResult MarkRevoked(DateTimeOffset now)
    {
        if (StateAt(now) is not PairingState.Failed)
            return new PairingUnavailableError();

        RevokedAt ??= now.ToUniversalTime();
        return this;
    }

    private static ValidationError InvalidCode() => new(["A user code is required."]);
}

public union PairingStartResult(Pairing, ValidationError);

public union PairingTransitionResult(Pairing, PairingUnavailableError);
