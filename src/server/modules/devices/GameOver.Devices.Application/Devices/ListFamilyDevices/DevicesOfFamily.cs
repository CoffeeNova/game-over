using Ardalis.Specification;
using GameOver.Devices.Domain.Devices;

namespace GameOver.Devices.Application.Devices.ListFamilyDevices;

// One family, not every family of the caller, oldest first.
internal sealed class DevicesOfFamily : Specification<Device>
{
    public DevicesOfFamily(Guid familyId)
    {
        Query
            .Where(device => device.FamilyId == familyId)
            .OrderBy(device => device.CreatedAt)
            .ThenBy(device => device.Id);
    }
}
