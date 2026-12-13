using Ardalis.Specification;
using GameOver.Identity.Application.Devices.Models;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Domain.Devices;

namespace GameOver.Identity.Application.Devices.Specifications;

public sealed class DeviceIdentityByProviderAccount : Specification<DeviceIdentity, RegisteredDevice>
{
    public DeviceIdentityByProviderAccount(ProviderAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        Query.ByProviderAccount(account);
        Query.Select(device => new RegisteredDevice(device.Id, device.FamilyId, device.Status));
    }
}
