using Ardalis.Specification;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Domain.Devices;

namespace GameOver.Identity.Application.Devices.Specifications;

public sealed record RegisteredDevice(Guid DeviceId, Guid FamilyId, DeviceIdentityStatus Status);

// Same columns as the unique index on issuer and subject.
public sealed class DeviceIdentityByProviderAccount : Specification<DeviceIdentity, RegisteredDevice>
{
    public DeviceIdentityByProviderAccount(ProviderAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        Query.Where(device => device.Issuer == account.Issuer && device.Subject == account.Subject);
        Query.Select(device => new RegisteredDevice(device.Id, device.FamilyId, device.Status));
    }
}
