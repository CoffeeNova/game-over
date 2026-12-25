using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Devices;
using GameOver.Devices.Application.Pairing.StartPairing;
using GameOver.Devices.Domain.Devices;
using GameOver.Devices.Domain.Pairing;
using GameOver.Identity.Contracts.Devices;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GameOver.Devices.Application.Pairing.ConfirmPairing;

// The writes of Devices and Identity are not atomic. The order is: commit the claim, commit the attempt, create the
// identity, then create the device and complete the pairing in one commit. Every failed or conflicting commit clears
// the change tracker, so the failure path reloads the pairing and decides again instead of reusing an instance.
public sealed class ConfirmPairingHandler : ICommandHandler<ConfirmPairingCommand, ConfirmPairingResult>
{
    private readonly ICallerContext _caller;
    private readonly IRepository<PairingRequest> _pairings;
    private readonly IRepository<Device> _devices;
    private readonly IReadRepository<Device> _deviceReader;
    private readonly IModuleCommits _commits;
    private readonly IDeviceIdentities _identities;
    private readonly TimeProvider _clock;
    private readonly ILogger<ConfirmPairingHandler> _logger;

    public ConfirmPairingHandler(
        ICallerContext caller,
        IRepository<PairingRequest> pairings,
        IRepository<Device> devices,
        IReadRepository<Device> deviceReader,
        [FromKeyedServices(DevicesModule.Key)] IModuleCommits commits,
        IDeviceIdentities identities,
        TimeProvider clock,
        ILogger<ConfirmPairingHandler> logger
    )
    {
        _caller = caller;
        _pairings = pairings;
        _devices = devices;
        _deviceReader = deviceReader;
        _commits = commits;
        _identities = identities;
        _clock = clock;
        _logger = logger;
    }

    public async ValueTask<ConfirmPairingResult> Handle(
        ConfirmPairingCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!_caller.IsMemberOf(command.FamilyId))
            return new NotFoundError();

        if (!DeviceName.IsValid(command.DeviceName))
            return DeviceName.Invalid();

        if (UserCode.Parse(command.UserCode) is not UserCode code)
            return new PairingCodeError();

        var pairing = await _pairings.FirstOrDefault(new PairingsWithUserCode(code), cancellationToken);
        return pairing is null ? new PairingCodeError() : await Decide(pairing, command, cancellationToken);
    }

    private DateTimeOffset Now => _clock.GetUtcNow();

    private async Task<ConfirmPairingResult> Decide(
        PairingRequest pairing,
        ConfirmPairingCommand command,
        CancellationToken cancellationToken
    )
    {
        var access = pairing.AccessFor(_caller.RequiredParentId, command.FamilyId, Now);
        return access switch
        {
            PairingAccess.Claimable => await Claim(pairing, command, cancellationToken),
            PairingAccess.Resumable => await Attempt(pairing, cancellationToken),
            PairingAccess.CompletedByCaller => await ReturnCompleted(pairing, cancellationToken),
            PairingAccess.LapsedByCaller => await AbandonLapsed(pairing, cancellationToken),
            PairingAccess.Unavailable => new PairingCodeError(),
            null => throw new UnreachableException(),
        };
    }

    private async Task<ConfirmPairingResult> Claim(
        PairingRequest pairing,
        ConfirmPairingCommand command,
        CancellationToken cancellationToken
    )
    {
        var deviceId = Guid.CreateVersion7();
        var claimed = pairing.Claim(deviceId, command.FamilyId, command.DeviceName, _caller.RequiredParentId, Now);
        if (claimed.Value is not PairingRequest || await Commit(cancellationToken) is not ChangesCommitted)
            return new PairingCodeError();

        _logger.LogInformation(
            "Pairing {PairingId} claimed for device {DeviceId} in family {FamilyId} by parent {ParentId}.",
            pairing.Id,
            deviceId,
            command.FamilyId,
            _caller.RequiredParentId
        );
        return await Attempt(pairing, cancellationToken);
    }

    private async Task<ConfirmPairingResult> Attempt(PairingRequest pairing, CancellationToken cancellationToken)
    {
        // The count is stored in its own commit, so an attempt whose later commit fails still counts.
        var recorded = pairing.RecordAttempt(Now);
        if (recorded.Value is not PairingRequest || await Commit(cancellationToken) is not ChangesCommitted)
            return new PairingCodeError();

        var created = await CreateIdentity(pairing, cancellationToken);
        if (created is not DeviceIdentityModel)
            return await Fail(pairing.Id, cancellationToken);

        return await Complete(pairing, cancellationToken);
    }

    private async Task<CreateDeviceIdentityResult> CreateIdentity(
        PairingRequest pairing,
        CancellationToken cancellationToken
    )
    {
        var deviceId = pairing.DeviceId ?? throw new UnreachableException();
        var familyId = pairing.FamilyId ?? throw new UnreachableException();
        var notAfter = (pairing.ConfirmedAt ?? throw new UnreachableException()) + PairingRequest.CompletionWindow;
        return await _identities.Create(
            new CreateDeviceIdentityRequest(deviceId, familyId, pairing.PublicKey, notAfter),
            cancellationToken
        );
    }

    private async Task<ConfirmPairingResult> Complete(PairingRequest pairing, CancellationToken cancellationToken)
    {
        var device = NewDevice(pairing);
        if (device is null || pairing.Complete(Now).Value is not PairingRequest)
            return await Fail(pairing.Id, cancellationToken);

        _devices.Add(device);
        if (await Commit(cancellationToken) is not ChangesCommitted)
            return await Fail(pairing.Id, cancellationToken);

        _logger.LogInformation("Pairing {PairingId} completed for device {DeviceId}.", pairing.Id, device.Id);
        return DeviceMapper.ToModel(device);
    }

    private static Device? NewDevice(PairingRequest pairing)
    {
        var created = Device.Create(
            pairing.DeviceId ?? throw new UnreachableException(),
            pairing.FamilyId ?? throw new UnreachableException(),
            pairing.DeviceName ?? throw new UnreachableException(),
            DevicePlatform.Windows,
            pairing.OsVersion,
            pairing.ClientVersion
        );
        return created.Value as Device;
    }

    private async Task<ConfirmPairingResult> Fail(Guid pairingId, CancellationToken cancellationToken)
    {
        var pairing = await _pairings.GetById(pairingId, cancellationToken);
        if (pairing is null)
            return new PairingCodeError();

        var access = pairing.AccessFor(_caller.RequiredParentId, pairing.FamilyId ?? Guid.Empty, Now);
        return access switch
        {
            PairingAccess.Resumable => Remaining(pairing),
            PairingAccess.CompletedByCaller => await ReturnCompleted(pairing, cancellationToken),
            PairingAccess.LapsedByCaller => await AbandonAfterFailure(pairing, cancellationToken),
            PairingAccess.Claimable or PairingAccess.Unavailable => new PairingCompletionFailedError(0),
            null => throw new UnreachableException(),
        };
    }

    private ConfirmPairingResult Remaining(PairingRequest pairing)
    {
        _logger.LogInformation(
            "Completing pairing {PairingId} failed, {RemainingAttempts} attempts remain.",
            pairing.Id,
            pairing.RemainingAttempts
        );
        return new PairingCompletionFailedError(pairing.RemainingAttempts);
    }

    private async Task<ConfirmPairingResult> AbandonAfterFailure(
        PairingRequest pairing,
        CancellationToken cancellationToken
    )
    {
        await Abandon(pairing, cancellationToken);
        return new PairingCompletionFailedError(0);
    }

    private async Task<ConfirmPairingResult> AbandonLapsed(PairingRequest pairing, CancellationToken cancellationToken)
    {
        await Abandon(pairing, cancellationToken);
        return new PairingCodeError();
    }

    // The identity is deactivated only after the abandonment is committed: a lost conflict means another request
    // completed or abandoned the row, and deactivating then could remove the identity of a finished pairing.
    private async Task Abandon(PairingRequest pairing, CancellationToken cancellationToken)
    {
        var deviceId = pairing.DeviceId ?? throw new UnreachableException();
        if (pairing.Abandon(Now).Value is not PairingRequest || await Commit(cancellationToken) is not ChangesCommitted)
            return;

        _logger.LogInformation("Pairing {PairingId} abandoned for device {DeviceId}.", pairing.Id, deviceId);
        var result = await _identities.Deactivate(deviceId, cancellationToken);
        if (result.Value is IdentityProviderUnavailableError)
            LogDeactivationFailed(pairing.Id, deviceId);
    }

    private void LogDeactivationFailed(Guid pairingId, Guid deviceId) =>
        _logger.LogWarning(
            "Deactivating the identity of pairing {PairingId} device {DeviceId} failed.",
            pairingId,
            deviceId
        );

    private async Task<ConfirmPairingResult> ReturnCompleted(
        PairingRequest pairing,
        CancellationToken cancellationToken
    )
    {
        var deviceId = pairing.DeviceId ?? throw new UnreachableException();
        var device = await _deviceReader.GetById(deviceId, cancellationToken);
        if (device is null)
            return new PairingCodeError();

        var identity = await _identities.Find(deviceId, cancellationToken);
        return identity.Value is DeviceIdentityModel ? DeviceMapper.ToModel(device) : new PairingCodeError();
    }

    private async Task<CommitResult> Commit(CancellationToken cancellationToken) =>
        await _commits.Commit(cancellationToken);
}
