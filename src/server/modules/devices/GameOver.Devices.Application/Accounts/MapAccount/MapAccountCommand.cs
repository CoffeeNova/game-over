using GameOver.BuildingBlocks.Contracts.Errors;
using Mediator;

namespace GameOver.Devices.Application.Accounts.MapAccount;

public sealed record MapAccountCommand(Guid DeviceId, Guid AccountId, Guid? ChildId) : ICommand<MapAccountResult>;

public sealed record AccountMappingSaved;

public union MapAccountResult(AccountMappingSaved, NotFoundError);
