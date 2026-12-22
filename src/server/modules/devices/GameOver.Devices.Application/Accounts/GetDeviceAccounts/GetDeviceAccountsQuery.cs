using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Accounts.Models;
using Mediator;

namespace GameOver.Devices.Application.Accounts.GetDeviceAccounts;

public sealed record GetDeviceAccountsQuery(Guid DeviceId) : IQuery<GetDeviceAccountsResult>;

public sealed record DeviceAccountsModel(IReadOnlyList<DeviceAccountModel> Accounts);

public union GetDeviceAccountsResult(DeviceAccountsModel, NotFoundError);
