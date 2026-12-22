using GameOver.Devices.Application.Accounts.Models;
using GameOver.Devices.Domain.Accounts;
using Riok.Mapperly.Abstractions;

namespace GameOver.Devices.Application.Accounts;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class DeviceAccountMapper
{
    public static partial DeviceAccountModel ToModel(DeviceAccount account);
}
