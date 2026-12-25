using Ardalis.Specification;
using GameOver.Windows.Application.Accounting;
using GameOver.Windows.Application.Data;
using GameOver.Windows.Application.Time;
using GameOver.Windows.Domain.Accounting;
using GameOver.Windows.UnitTests.Time;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using static GameOver.Windows.UnitTests.Sessions.TestSessions;

namespace GameOver.Windows.UnitTests.Accounting;

public class UsageTodayTests
{
    private ServiceClock _clock = null!;
    private IRepository<UsageInterval> _intervals = null!;
    private UsageToday _usage = null!;

    [SetUp]
    public void SetUp()
    {
        _clock = new ServiceClock(new FakeTimeProvider(), new FakeUptimeClock(), new FakeLogger<ServiceClock>());
        _intervals = Substitute.For<IRepository<UsageInterval>>();
        _intervals.List(Arg.Any<ISpecification<UsageInterval>>(), Arg.Any<CancellationToken>()).Returns([]);
        _usage = new UsageToday(_intervals, _clock);
    }

    [Test]
    public async Task Get_ReturnsDayUnknown_WhenTimeZoneIsMissing()
    {
        // Act
        var result = await _usage.Get(SidA, Token);

        // Assert
        result.Value.ShouldBeOfType<DayUnknown>();
        _intervals.ReceivedCalls().ShouldBeEmpty();
    }

    [Test]
    public async Task Get_ReportsUnverified_WhenServerTimeIsMissing()
    {
        // Arrange
        _clock.Restore(null, "Europe/Berlin");

        // Act
        var result = await _usage.Get(SidA, Token);

        // Assert
        result.Value.ShouldBeOfType<DayUsage>().IsVerified.ShouldBeFalse();
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;
}
