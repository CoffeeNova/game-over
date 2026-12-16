using GameOver.Devices.Domain.Devices;

namespace GameOver.Devices.Application.Devices.ReportClient;

/// <summary>Marks a validated client report for persistence as a complete version pair.</summary>
public interface IClientReportPersistence
{
    /// <summary>Marks both versions for the next unit-of-work save, including unchanged values.</summary>
    void MarkReported(Device device);
}
