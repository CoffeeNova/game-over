using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Identity.Application.IdentityProvider;
using Mediator;

namespace GameOver.Identity.Application.Devices.IdentifyDevice;

public sealed record IdentifyDeviceQuery(ProviderAccount Account, Guid FamilyId) : IQuery<IdentifyDeviceResult>
{
    public override string ToString() => nameof(IdentifyDeviceQuery);
}

public sealed record IdentifiedDevice(Guid DeviceId, Guid FamilyId)
{
    public override string ToString() => $"{nameof(IdentifiedDevice)} {DeviceId}";
}

public sealed record FamilyMismatchError : IError;

public union IdentifyDeviceResult(IdentifiedDevice, NotFoundError, FamilyMismatchError);
