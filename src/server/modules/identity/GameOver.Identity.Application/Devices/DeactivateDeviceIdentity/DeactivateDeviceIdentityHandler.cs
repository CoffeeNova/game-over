using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Domain.Devices;
using Mediator;
using Microsoft.Extensions.Logging;

namespace GameOver.Identity.Application.Devices.DeactivateDeviceIdentity;

// The provider is deactivated before the row, so a failure in between leaves an active row and the retry repeats both.
public sealed class DeactivateDeviceIdentityHandler
    : ICommandHandler<DeactivateDeviceIdentityCommand, DeactivateDeviceIdentityResult>
{
    private readonly IDeviceIdentityLock _lock;
    private readonly IRepository<DeviceIdentity> _identities;
    private readonly IMachineIdentities _provider;
    private readonly TimeProvider _time;
    private readonly ILogger<DeactivateDeviceIdentityHandler> _logger;

    public DeactivateDeviceIdentityHandler(
        IDeviceIdentityLock deviceLock,
        IRepository<DeviceIdentity> identities,
        IMachineIdentities provider,
        TimeProvider time,
        ILogger<DeactivateDeviceIdentityHandler> logger
    )
    {
        _lock = deviceLock;
        _identities = identities;
        _provider = provider;
        _time = time;
        _logger = logger;
    }

    public async ValueTask<DeactivateDeviceIdentityResult> Handle(
        DeactivateDeviceIdentityCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);
        await _lock.Acquire(command.DeviceId, cancellationToken);
        try
        {
            return await DeactivateLocked(command.DeviceId, cancellationToken);
        }
        catch (MachineIdentityProviderException exception)
        {
            _logger.LogWarning(exception, "Identity provider call failed for device {DeviceId}.", command.DeviceId);
            return new IdentityProviderUnavailableError();
        }
    }

    private async Task<DeactivateDeviceIdentityResult> DeactivateLocked(
        Guid deviceId,
        CancellationToken cancellationToken
    )
    {
        var identity = await _identities.GetById(deviceId, cancellationToken);
        if (identity is null)
            return await DeactivateUnstored(deviceId, cancellationToken);

        if (identity.IsActive)
            await Deactivate(identity, cancellationToken);

        return new DeviceIdentityDeactivated(deviceId);
    }

    private async Task Deactivate(DeviceIdentity identity, CancellationToken cancellationToken)
    {
        await _provider.Deactivate(identity.Subject, cancellationToken);
        identity.Deactivate(_time.GetUtcNow());
        _logger.LogInformation("Deactivating device identity {DeviceId}.", identity.Id);
    }

    // A create that failed after the provider call may have left a machine user without a row.
    private async Task<DeactivateDeviceIdentityResult> DeactivateUnstored(
        Guid deviceId,
        CancellationToken cancellationToken
    )
    {
        var user = await _provider.FindMachineUser(deviceId, cancellationToken);
        if (user is null)
            return new NotFoundError();

        if (user.IsActive)
            await _provider.Deactivate(user.Subject, cancellationToken);

        _logger.LogInformation("Deactivated unstored machine identity of device {DeviceId}.", deviceId);
        return new DeviceIdentityDeactivated(deviceId);
    }
}
