using GameOver.Identity.Application.Devices.CreateDeviceIdentity;
using GameOver.Identity.Application.Devices.DeactivateDeviceIdentity;
using GameOver.Identity.Application.Devices.FindDeviceIdentity;
using GameOver.Identity.Contracts.Devices;
using Mediator;

namespace GameOver.Identity.Application.Devices;

internal sealed class DeviceIdentities : IDeviceIdentities
{
    private readonly ISender _sender;

    public DeviceIdentities(ISender sender)
    {
        _sender = sender;
    }

    public async Task<CreateDeviceIdentityResult> Create(
        CreateDeviceIdentityRequest request,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        var command = new CreateDeviceIdentityCommand(
            request.DeviceId,
            request.FamilyId,
            request.PublicKey,
            request.NotAfter
        );
        return await _sender.Send(command, cancellationToken);
    }

    public async Task<FindDeviceIdentityResult> Find(Guid deviceId, CancellationToken cancellationToken) =>
        await _sender.Send(new FindDeviceIdentityQuery(deviceId), cancellationToken);

    public async Task<DeactivateDeviceIdentityResult> Deactivate(Guid deviceId, CancellationToken cancellationToken) =>
        await _sender.Send(new DeactivateDeviceIdentityCommand(deviceId), cancellationToken);
}
