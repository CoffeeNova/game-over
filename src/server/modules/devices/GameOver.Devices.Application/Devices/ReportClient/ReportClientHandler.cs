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
    private readonly IClientVersionWrites _versionWrites;
    private readonly ILogger<ReportClientHandler> _logger;

    public ReportClientHandler(
        IRepository<Device> devices,
        ICallerContext caller,
        IClientVersionWrites versionWrites,
        ILogger<ReportClientHandler> logger
    )
    {
        _devices = devices;
        _caller = caller;
        _versionWrites = versionWrites;
        _logger = logger;
    }

    public async ValueTask<ReportClientResult> Handle(ReportClientCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var device = await _devices.GetById(_caller.RequiredDeviceId, cancellationToken);
        if (device is null)
            return new NotFoundError();
        if (device.ReportClient(command.OsVersion, command.ClientVersion) is { } invalid)
            return invalid;

        _versionWrites.MarkPairWritten(device);
        _logger.LogInformation("Updating client versions for device {DeviceId}.", device.Id);
        return DeviceMapper.ToModel(device);
    }
}
