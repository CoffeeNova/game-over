using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.BuildingBlocks.Domain;
using GameOver.Devices.Domain.Devices;

namespace GameOver.Devices.Domain.Pairing;

public sealed class PairingRequest : AggregateRoot
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    private PairingRequest(
        string userCode,
        string publicKey,
        string osVersion,
        string clientVersion,
        DateTimeOffset startedAt
    )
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

    public DateTimeOffset? ConfirmedAt { get; private set; }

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

        return new PairingRequest(code.Value, normalizedPublicKey, osVersion, clientVersion, now.ToUniversalTime());
    }

    /// <summary>A confirmed pairing stays confirmed after its original expiry.</summary>
    public PairingState StateAt(DateTimeOffset now)
    {
        if (ConfirmedAt.HasValue)
            return PairingState.Confirmed;

        return now < ExpiresAt ? PairingState.Pending : PairingState.Expired;
    }

    /// <summary>Claims a pending pairing once; expired or previously confirmed pairings are unavailable.</summary>
    public PairingConfirmResult Confirm(Guid deviceId, DateTimeOffset now)
    {
        if (StateAt(now) is not PairingState.Pending)
            return new PairingUnavailableError();

        DeviceId = deviceId;
        ConfirmedAt = now.ToUniversalTime();
        return this;
    }

    private static ValidationError InvalidCode() => new(["A user code is required."]);
}

public union PairingStartResult(PairingRequest, ValidationError);

public union PairingConfirmResult(PairingRequest, PairingUnavailableError);
