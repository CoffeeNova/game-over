using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Devices.Models;
using Mediator;

namespace GameOver.Devices.Application.Devices.ReportClient;

public sealed record ReportClientCommand(string OsVersion, string ClientVersion) : ICommand<ReportClientResult>;

public union ReportClientResult(DeviceModel, ValidationError, NotFoundError);
