using GameOver.BuildingBlocks.Contracts.Errors;
using Mediator;

namespace GameOver.Devices.Application.Accounts.MapAccount;

public sealed record MapAccountCommand(Guid DeviceId, Guid AccountId, Guid? ChildId) : ICommand<MapAccountResult>;

public sealed record AccountMapped;

public union MapAccountResult(AccountMapped, NotFoundError);
