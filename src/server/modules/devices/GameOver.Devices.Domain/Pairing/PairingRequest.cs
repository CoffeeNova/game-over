using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.BuildingBlocks.Domain;
using GameOver.Devices.Domain.Devices;

namespace GameOver.Devices.Domain.Pairing;

public sealed class PairingRequest : AggregateRoot
{
    public const int MaxCompletionAttempts = 3;

    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan CompletionWindow = TimeSpan.FromMinutes(10);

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

    public Guid? FamilyId { get; private set; }

    public string? DeviceName { get; private set; }

    public Guid? ClaimedBy { get; private set; }

    public int CompletionAttempts { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public DateTimeOffset? AbandonedAt { get; private set; }

    public DateTimeOffset? IdentityReleasedAt { get; private set; }

    /// <summary>Starts a pairing using the public key already normalized by Identity.</summary>
    public static PairingStartResult Start(
        UserCode code,
        string normalizedPublicKey,
        string osVersion,
        string clientVersion,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(code);
        if (ClientVersions.Validate(osVersion, clientVersion) is ValidationError invalid)
            return invalid;

        return new PairingRequest(code.Value, normalizedPublicKey, osVersion, clientVersion, now.ToUniversalTime());
    }

    public int RemainingAttempts => Math.Max(0, MaxCompletionAttempts - CompletionAttempts);

    // Attempts never change the state: the last attempt is recorded before its provider call and must still complete.
    public PairingState StateAt(DateTimeOffset now)
    {
        if (CompletedAt.HasValue)
            return PairingState.Completed;
        if (AbandonedAt.HasValue)
            return PairingState.Abandoned;
        if (ConfirmedAt is { } claimedAt)
            return now < claimedAt + CompletionWindow ? PairingState.Claimed : PairingState.ClaimLapsed;

        return now < ExpiresAt ? PairingState.Pending : PairingState.Expired;
    }

    public PairingAccess AccessFor(Guid parentId, Guid familyId, DateTimeOffset now)
    {
        var isCaller = ClaimedBy == parentId && FamilyId == familyId;
        return StateAt(now) switch
        {
            PairingState.Pending => new PairingAccess.Claimable(),
            PairingState.Claimed when isCaller && RemainingAttempts > 0 => new PairingAccess.Resumable(),
            PairingState.Claimed or PairingState.ClaimLapsed when isCaller => new PairingAccess.LapsedByCaller(),
            PairingState.Completed when isCaller => new PairingAccess.CompletedByCaller(),
            _ => new PairingAccess.Unavailable(),
        };
    }

    public PairingClaimResult Claim(Guid deviceId, Guid familyId, string deviceName, Guid parentId, DateTimeOffset now)
    {
        if (StateAt(now) is not PairingState.Pending)
            return new PairingUnavailableError();

        DeviceId = deviceId;
        FamilyId = familyId;
        DeviceName = deviceName.Trim();
        ClaimedBy = parentId;
        ConfirmedAt = now.ToUniversalTime();
        return this;
    }

    public PairingStepResult RecordAttempt(DateTimeOffset now)
    {
        if (StateAt(now) is not PairingState.Claimed || RemainingAttempts == 0)
            return new PairingUnavailableError();

        CompletionAttempts++;
        return this;
    }

    public PairingStepResult Complete(DateTimeOffset now)
    {
        if (StateAt(now) is not PairingState.Claimed)
            return new PairingUnavailableError();

        CompletedAt = now.ToUniversalTime();
        DeviceName = null;
        return this;
    }

    public PairingStepResult Abandon(DateTimeOffset now)
    {
        if (StateAt(now) is not (PairingState.Claimed or PairingState.ClaimLapsed))
            return new PairingUnavailableError();

        AbandonedAt = now.ToUniversalTime();
        DeviceName = null;
        return this;
    }

    public PairingStepResult ReleaseIdentity(DateTimeOffset now)
    {
        if (!AbandonedAt.HasValue || IdentityReleasedAt.HasValue)
            return new PairingUnavailableError();

        IdentityReleasedAt = now.ToUniversalTime();
        return this;
    }
}

public union PairingStartResult(PairingRequest, ValidationError);

public union PairingClaimResult(PairingRequest, PairingUnavailableError);

public union PairingStepResult(PairingRequest, PairingUnavailableError);
