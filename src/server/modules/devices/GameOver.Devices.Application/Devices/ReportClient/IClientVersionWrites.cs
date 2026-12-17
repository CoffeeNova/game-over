using GameOver.Devices.Domain.Devices;

namespace GameOver.Devices.Application.Devices.ReportClient;

public interface IClientVersionWrites
{
    // Both columns are written even when unchanged, so concurrent reports keep the last pair.
    void MarkPairWritten(Device device);
}
