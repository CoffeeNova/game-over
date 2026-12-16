using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Application.Callers;
using GameOver.Devices.Domain.Devices;
using Mediator;
using Microsoft.Extensions.Logging;

namespace GameOver.Devices.Application.Devices.ReportClient;

public sealed class ReportClientHandler : ICommandHandler<ReportClientCommand, ReportClientResult>
{
    private readonly IRepository<Device> _devices;
    private readonly ICallerContext _caller;
    private readonly IClientReportPersistence _reports;
    private readonly ILogger<ReportClientHandler> _logger;

    public ReportClientHandler(
        IRepository<Device> devices,
        ICallerContext caller,
        IClientReportPersistence reports,
        ILogger<ReportClientHandler> logger
    )
    {
        _devices = devices;
        _caller = caller;
        _reports = reports;
        _logger = logger;
    }

    public async ValueTask<ReportClientResult> Handle(ReportClientCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var device = await _devices.FirstOrDefault(new DeviceById(_caller.RequiredDeviceId), cancellationToken);
        if (device is null)
            return new NotFoundError();
        if (device.ReportClient(command.OsVersion, command.ClientVersion) is { } invalid)
            return invalid;

        _reports.MarkReported(device);
        _logger.LogInformation("Updated client versions for device {DeviceId}.", device.Id);
        return DeviceMapper.ToModel(device);
    }
}
