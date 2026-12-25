using GameOver.Windows.Application.Time;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Windows.IntegrationTests.Support;

// The uptime moves only through Advance, so the time of the clock stands still otherwise.
internal sealed class ServiceClockFixture
{
    private TimeSpan _uptime = TimeSpan.FromHours(1);

    public ServiceClockFixture(DateTimeOffset deviceTime)
    {
        var uptime = Substitute.For<IUptimeClock>();
        uptime.Elapsed.Returns(_ => _uptime);
        DeviceClock = new FakeTimeProvider(deviceTime);
        Clock = new ServiceClock(DeviceClock, uptime, new FakeLogger<ServiceClock>());
    }

    public FakeTimeProvider DeviceClock { get; }

    public ServiceClock Clock { get; }

    public void Advance(TimeSpan by) => _uptime += by;
}
