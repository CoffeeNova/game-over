using GameOver.Devices.Application.Accounts.Models;
using GameOver.Shared.Contracts.Devices;
using Riok.Mapperly.Abstractions;

namespace GameOver.Devices.Api.Accounts;

[Mapper]
internal static partial class AccountResponseMapper
{
    public static partial DeviceAccountResponse ToResponse(DeviceAccountModel model);
}
