using GameOver.Devices.Application.Devices.ReportClient;
using GameOver.Devices.Domain.Devices;
using GameOver.Devices.Infrastructure.Data;

namespace GameOver.Devices.Infrastructure.Devices.ReportClient;

internal sealed class ClientReportPersistence : IClientReportPersistence
{
    private readonly DevicesDbContext _context;

    public ClientReportPersistence(DevicesDbContext context)
    {
        _context = context;
    }

    public void MarkReported(Device device)
    {
        ArgumentNullException.ThrowIfNull(device);
        var entry = _context.Entry(device);
        entry.Property(item => item.OsVersion).IsModified = true;
        entry.Property(item => item.ClientVersion).IsModified = true;
    }
}
