using GameOver.Windows.Application.Time;
using GameOver.Windows.UnitTests.Support;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace GameOver.Windows.UnitTests.Time;

public class ServiceClockLogTests
{
    private static readonly DateTimeOffset _device = new(2027, 1, 3, 10, 0, 0, TimeSpan.Zero);

    private const string Zone = "Europe/Berlin";

    private FakeLogger<ServiceClock> _logger = null!;
    private ServiceClock _clock = null!;

    [SetUp]
    public void SetUp()
    {
        _logger = new FakeLogger<ServiceClock>();
        _clock = new ServiceClock(new FakeTimeProvider(_device), new FakeUptimeClock(), _logger);
    }

    [Test]
    public void Synchronize_LogsCorrectionOnce_WhenTimeBecomesVerified()
    {
        // Arrange
        _clock.Synchronize(_device.AddSeconds(-90.4), Zone);

        // Act
        _clock.Synchronize(_device.AddSeconds(-80), Zone);

        // Assert
        var record = Records.ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Information);
        record.GetStructuredStateValue("CorrectionSeconds").ShouldBe("-90");
    }

    [Test]
    public void Restore_LogsStoredMomentUse_WhenDeviceClockIsBehind()
    {
        // Act
        _clock.Restore(_device.AddDays(1), Zone);

        // Assert
        Records.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Information);
        AssertNoTimeZone();
    }

    [Test]
    public void Restore_LogsNothing_WhenDeviceClockIsAhead()
    {
        // Act
        _clock.Restore(_device.AddDays(-1), Zone);

        // Assert
        Records.ShouldBeEmpty();
    }

    [Test]
    public void Synchronize_LogsWarningWithoutId_WhenTimeZoneIsUnknown()
    {
        // Act
        _clock.Synchronize(_device, "Not/AZone");

        // Assert
        Warnings.ShouldHaveSingleItem();
        AssertNoTimeZone();
    }

    [Test]
    public void Synchronize_LogsOneWarning_WhenTimeZoneStaysUnknown()
    {
        // Arrange
        _clock.Synchronize(_device, "Not/AZone");

        // Act
        _clock.Synchronize(_device, "Not/AZone");

        // Assert
        Warnings.ShouldHaveSingleItem();
    }

    private IReadOnlyList<FakeLogRecord> Records => _logger.Collector.GetSnapshot();

    private IReadOnlyList<FakeLogRecord> Warnings => [.. Records.Where(record => record.Level == LogLevel.Warning)];

    private void AssertNoTimeZone()
    {
        var texts = Records.SelectMany(LogTexts.Of).ToList();
        texts.ShouldNotContain(text => text.Contains(Zone, StringComparison.Ordinal));
        texts.ShouldNotContain(text => text.Contains("Not/AZone", StringComparison.Ordinal));
    }
}
