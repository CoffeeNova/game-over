using GameOver.Windows.Application.Agents;
using GameOver.Windows.UnitTests.Support;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using static GameOver.Windows.UnitTests.Sessions.TestSessions;

namespace GameOver.Windows.UnitTests.Agents;

public class AgentSupervisorLogTests
{
    private SupervisorFixture _fixture = null!;

    [SetUp]
    public void SetUp() => _fixture = new SupervisorFixture();

    [TearDown]
    public async Task TearDown() => await _fixture.DisposeAsync();

    [Test]
    public async Task Run_WarnsOncePerSeries_WhenSameStartErrorRepeats()
    {
        // Arrange
        _fixture.Processes.Fail(1, Failure(2));
        _fixture.Sessions.Read(ChildA());

        // Act
        _fixture.Start();
        await _fixture.PassDelay();
        await _fixture.PassDelay();
        await PassDelayAfter(() => _fixture.Processes.Fail(1, Failure(5)));
        await PassDelayAfter(() => _fixture.Processes.Recover(1));
        var agent = await _fixture.WaitForStart(1);
        _fixture.Processes.Fail(1, Failure(2));
        agent.Exit();
        await _fixture.PassDelay();
        await _fixture.Time.WaitForDelay(Token);
        await _fixture.Stop();

        // Assert
        var warnings = Records.Where(record => record.Level == LogLevel.Warning).ToList();
        warnings.Select(record => record.GetStructuredStateValue("Win32Error")).ShouldBe(["2", "5", "2"]);
        warnings.ShouldAllBe(record => record.GetStructuredStateValue("Step") == "CreateProcess");
        warnings.ShouldAllBe(record => record.GetStructuredStateValue("SessionId") == "1");
    }

    [Test]
    public async Task Run_LogsNothing_WhenSessionHasNoUser()
    {
        // Arrange
        _fixture.Processes.Fail(1, new SessionWithoutUser());
        _fixture.Sessions.Read(ChildA());

        // Act
        _fixture.Start();
        await _fixture.PassDelay();
        await _fixture.Time.WaitForDelay(Token);
        await _fixture.Stop();

        // Assert
        Records.ShouldBeEmpty();
    }

    [Test]
    public async Task Run_LogsStartAndExit_WhenAgentStartsAndExits()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA());

        // Act
        _fixture.Start();
        var agent = await _fixture.WaitForStart(1);
        agent.Exit();
        await _fixture.Time.WaitForDelay(Token);
        await _fixture.Stop();

        // Assert
        Records.Count.ShouldBe(2);
        Records.ShouldAllBe(record => record.Level == LogLevel.Information);
        Records.ShouldAllBe(record => record.GetStructuredStateValue("SessionId") == "1");
        Records[0].Message.ShouldContain("started");
        Records[1].Message.ShouldContain("exited");
        Records[1].GetStructuredStateValue("DelaySeconds").ShouldBe("1");
    }

    [Test]
    public async Task Run_WarnsThatAgentStillRuns_WhenAgentIgnoresEnd()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA());
        _fixture.Start();
        var agent = await _fixture.WaitForStart(1);
        agent.IgnoreTerminate();

        // Act
        await _fixture.Cancel();
        await _fixture.PassDelay();
        await _fixture.WaitForEnd();

        // Assert
        var warning = Records.Where(record => record.Level == LogLevel.Warning).ShouldHaveSingleItem();
        warning.GetStructuredStateValue("SessionId").ShouldBe("1");
    }

    [Test]
    public async Task Run_LogsLeftovers_WhenSomeWereEnded()
    {
        // Arrange
        _fixture.Processes.Leftovers = new EndedAgents(2, [5, null]);

        // Act
        _fixture.Start();
        await _fixture.Stop();

        // Assert
        Records.Select(record => record.Level).ShouldBe([LogLevel.Information, LogLevel.Warning, LogLevel.Warning]);
        Records[0].GetStructuredStateValue("Count").ShouldBe("2");
        Records[1].GetStructuredStateValue("Win32Error").ShouldBe("5");
        Records[2].Message.ShouldContain("still running");
    }

    [Test]
    public async Task Run_LogsNoLeftovers_WhenNoneWereFound()
    {
        // Act
        _fixture.Start();
        await _fixture.Stop();

        // Assert
        Records.ShouldBeEmpty();
    }

    [Test]
    public async Task Run_LogsNoSid_WhenAgentStartsFailsAndEnds()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA());
        _fixture.Start();

        // Act
        var agent = await _fixture.WaitForStart(1);
        _fixture.Processes.Fail(1, Failure(5));
        agent.Exit();
        await _fixture.PassDelay();
        await _fixture.Time.WaitForDelay(Token);
        _fixture.Sessions.Read(ChildB());
        await _fixture.WaitForStart(2);
        await _fixture.Stop();

        // Assert
        Records.Count.ShouldBe(4);
        Records.SelectMany(LogTexts.Of).ShouldNotContain(text => text.Contains("S-1-", StringComparison.Ordinal));
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private IReadOnlyList<FakeLogRecord> Records => _fixture.Logger.Collector.GetSnapshot();

    private static AgentStartFailedError Failure(int error) => new(AgentStartStep.CreateProcess, error);

    // The change is made while the supervisor waits, so it applies to the next start.
    private async Task PassDelayAfter(Action change)
    {
        var delay = await _fixture.Time.WaitForDelay(Token);
        change();
        _fixture.Time.Advance(delay);
    }
}
