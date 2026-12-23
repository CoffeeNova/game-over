using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using static GameOver.Windows.UnitTests.Accounting.MeterFixture;

namespace GameOver.Windows.UnitTests.Accounting;

public class UsageMeterLogTests
{
    private MeterFixture _fixture = null!;

    [SetUp]
    public void SetUp() => _fixture = new MeterFixture();

    [Test]
    public void Measure_LogsOneWarning_WhenStateStaysUnknown()
    {
        // Arrange
        _fixture.SetStateAge(null);

        // Act
        _fixture.Measure();
        _fixture.Measure();

        // Assert
        Records.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
    }

    [Test]
    public void Measure_LogsRecovery_WhenStateIsKnownAgain()
    {
        // Arrange
        _fixture.SetStateAge(null);
        _fixture.Measure();
        _fixture.SetStateAge(TimeSpan.Zero);

        // Act
        _fixture.Measure();
        _fixture.Measure();

        // Assert
        Records.Select(record => record.Level).ShouldBe([LogLevel.Warning, LogLevel.Information]);
    }

    [Test]
    public void Measure_LogsNoSid_WhenStateChanges()
    {
        // Arrange
        _fixture.SetSessions(ActiveA);

        // Act
        _fixture.Measure();
        _fixture.SetStateAge(TimeSpan.FromMinutes(3));
        _fixture.Measure();
        _fixture.SetStateAge(TimeSpan.Zero);
        _fixture.Measure();

        // Assert
        Records.ShouldNotBeEmpty();
        Records.SelectMany(Texts).ShouldNotContain(text => text.Contains("S-1-", StringComparison.Ordinal));
    }

    private IReadOnlyList<FakeLogRecord> Records => _fixture.Logger.Collector.GetSnapshot();

    private static IEnumerable<string> Texts(FakeLogRecord record) =>
        [record.Message, .. record.StructuredState?.Select(value => value.Value ?? string.Empty) ?? []];
}
