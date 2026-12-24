using GameOver.Windows.Application.Agents;
using GameOver.Windows.Application.Sessions;
using static GameOver.Windows.UnitTests.Sessions.TestSessions;

namespace GameOver.Windows.UnitTests.Agents;

public class AgentSupervisorTests
{
    private SupervisorFixture _fixture = null!;

    [SetUp]
    public void SetUp() => _fixture = new SupervisorFixture();

    [TearDown]
    public async Task TearDown() => await _fixture.DisposeAsync();

    [Test]
    public async Task Run_EndsLeftoversFirst_WhenServiceStarts()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA());

        // Act
        _fixture.Start();
        await _fixture.WaitForStart(1);

        // Assert
        _fixture.Processes.Calls.ShouldBe(["EndAll", "Start 1"]);
        _fixture.Processes.Executables.ShouldAllBe(path => path == SupervisorFixture.Executable);
    }

    [Test]
    public async Task Run_StartsAgentInEachSession_WhenTwoUsersAreSignedIn()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA(), ChildB());

        // Act
        _fixture.Start();
        await _fixture.WaitForStart(1);
        await _fixture.WaitForStart(2);

        // Assert
        _fixture.Processes.Starts.ShouldBe([1, 2], ignoreOrder: true);
    }

    [Test]
    public async Task Run_StartsAgent_WhenUserSignsInLater()
    {
        // Arrange
        _fixture.Start();
        var startsBefore = _fixture.Processes.Starts;

        // Act
        _fixture.Sessions.Read(ChildA());
        await _fixture.WaitForStart(1);

        // Assert
        startsBefore.ShouldBeEmpty();
        _fixture.Processes.Starts.ShouldBe([1]);
    }

    [Test]
    public async Task Run_KeepsAgent_WhenOnlyLockAndConsoleStateChange()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA());
        _fixture.Start();
        var agent = await _fixture.WaitForStart(1);

        // Act
        _fixture.Sessions.Read(ChildA(console: false, SessionLockState.Locked));
        _fixture.Sessions.Read(ChildA(console: false, SessionLockState.Locked), ChildB(console: true));
        await _fixture.WaitForStart(2);

        // Assert
        _fixture.Processes.Starts.ShouldBe([1, 2]);
        agent.IsTerminated.ShouldBeFalse();
    }

    [Test]
    public async Task Run_RestartsWithGrowingDelays_WhenAgentKeepsExiting()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA());
        _fixture.Start();

        // Act
        var delays = await ExitRepeatedly(6);

        // Assert
        delays.ShouldBe([1, 2, 5, 10, 10, 10]);
    }

    [Test]
    public async Task Run_DoesNotRestartEarly_WhenDelayIsNotOver()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA());
        _fixture.Start();
        var agent = await _fixture.WaitForStart(1);
        agent.Exit();
        await _fixture.Time.WaitForDelay(Token);

        // Act
        _fixture.Time.Advance(TimeSpan.FromMilliseconds(999));
        await Task.Delay(50, Token); // A wrong restart would run on the thread pool.
        var startsBefore = _fixture.Processes.Starts;
        _fixture.Time.Advance(TimeSpan.FromMilliseconds(1));
        await _fixture.WaitForStart(1);

        // Assert
        startsBefore.ShouldBe([1]);
        _fixture.Processes.Starts.ShouldBe([1, 1]);
    }

    [Test]
    public async Task Run_RestartsAfterOneSecond_WhenAgentRanForSixtySeconds()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA());
        _fixture.Start();
        await ExitRepeatedly(3);
        var agent = await _fixture.WaitForStart(1);

        // Act
        _fixture.Time.Advance(TimeSpan.FromSeconds(60));
        agent.Exit();
        var delay = await _fixture.PassDelay();

        // Assert
        delay.ShouldBe(1);
    }

    [Test]
    public async Task Run_RetriesWithGrowingDelays_WhenStartFails()
    {
        // Arrange
        _fixture.Processes.Fail(1, new AgentStartFailedError(AgentStartStep.CreateProcess, 2));
        _fixture.Sessions.Read(ChildA());

        // Act
        _fixture.Start();
        var first = await _fixture.PassDelay();
        var second = await _fixture.PassDelay();
        var third = await _fixture.Time.WaitForDelay(Token);
        _fixture.Processes.Recover(1);
        _fixture.Time.Advance(third);
        await _fixture.WaitForStart(1);

        // Assert
        new[] { first, second, third.TotalSeconds }.ShouldBe([1, 2, 5]);
        _fixture.Processes.Starts.Count.ShouldBe(4);
    }

    [Test]
    public async Task Run_StartsDelaysFromOneSecond_WhenAnotherSessionHasLongerDelays()
    {
        // Arrange
        _fixture.Processes.Fail(1, new SessionWithoutUser());
        _fixture.Processes.Fail(2, new SessionWithoutUser());
        _fixture.Sessions.Read(ChildA());
        _fixture.Start();
        await _fixture.PassDelay();
        await _fixture.PassDelay();
        var longer = await _fixture.Time.WaitForDelay(Token);

        // Act
        _fixture.Sessions.Read(ChildA(), ChildB());
        var delay = await _fixture.Time.WaitForDelay(Token);

        // Assert
        longer.ShouldBe(TimeSpan.FromSeconds(5));
        delay.ShouldBe(TimeSpan.FromSeconds(1));
    }

    [Test]
    public async Task Run_RetriesStart_WhenSessionHasNoUser()
    {
        // Arrange
        _fixture.Processes.Fail(1, new SessionWithoutUser());
        _fixture.Sessions.Read(ChildA());

        // Act
        _fixture.Start();
        var delay = await _fixture.Time.WaitForDelay(Token);
        _fixture.Processes.Recover(1);
        _fixture.Time.Advance(delay);
        await _fixture.WaitForStart(1);

        // Assert
        delay.ShouldBe(TimeSpan.FromSeconds(1));
        _fixture.Processes.Starts.ShouldBe([1, 1]);
    }

    [Test]
    public async Task Run_StartsOtherSession_WhenOneSessionFails()
    {
        // Arrange
        _fixture.Processes.Fail(1, new AgentStartFailedError(AgentStartStep.CreateProcess, 2));
        _fixture.Sessions.Read(ChildA(), ChildB());

        // Act
        _fixture.Start();
        var other = await _fixture.WaitForStart(2);
        await _fixture.PassDelay();
        await _fixture.PassDelay();

        // Assert
        other.IsTerminated.ShouldBeFalse();
        _fixture.Processes.Starts.Count(session => session == 2).ShouldBe(1);
    }

    [Test]
    public async Task Run_EndsAgent_WhenSessionEnds()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA(), ChildB());
        _fixture.Start();
        var ended = await _fixture.WaitForStart(1);
        var kept = await _fixture.WaitForStart(2);

        // Act
        _fixture.Sessions.Read(ChildB());
        await ended.WaitForDispose(Token);

        // Assert
        ended.IsTerminated.ShouldBeTrue();
        kept.IsTerminated.ShouldBeFalse();
    }

    [Test]
    public async Task Run_DoesNotRestart_WhenSessionEndsDuringDelay()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA());
        _fixture.Start();
        var agent = await _fixture.WaitForStart(1);
        agent.Exit();
        await _fixture.Time.WaitForDelay(Token);

        // Act
        _fixture.Sessions.Read(ChildB());
        await _fixture.WaitForStart(2);
        _fixture.Time.Advance(TimeSpan.FromMinutes(1));

        // Assert
        _fixture.Processes.Starts.ShouldBe([1, 2]);
    }

    [Test]
    public async Task Run_ReplacesAgent_WhenSessionNumberIsReusedByAnotherUser()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA());
        _fixture.Start();
        await _fixture.WaitForStart(1);

        // Act
        _fixture.Sessions.Read(new SessionReading(1, SidB, IsActiveConsole: true, SessionLockState.Unlocked));
        await _fixture.WaitForStart(1);

        // Assert
        _fixture.Processes.Calls.ShouldBe(["EndAll", "Start 1", "Terminate 1", "Start 1"]);
    }

    [Test]
    public async Task Run_StartsOtherSession_WhenEndedAgentStillRuns()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA());
        _fixture.Start();
        var ended = await _fixture.WaitForStart(1);
        ended.IgnoreTerminate();

        // Act
        _fixture.Sessions.Read(ChildB());
        await _fixture.WaitForStart(2);
        var endedWasRunning = !ended.IsDisposed;
        ended.Exit();

        // Assert
        endedWasRunning.ShouldBeTrue();
    }

    [Test]
    public async Task Run_WaitsForOldAgent_WhenReusedSessionStillHasOne()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA());
        _fixture.Start();
        var old = await _fixture.WaitForStart(1);
        old.IgnoreTerminate();

        // Act
        _fixture.Sessions.Read(new SessionReading(1, SidB, IsActiveConsole: true, SessionLockState.Unlocked));
        await _fixture.Time.WaitForDelay(Token);
        await Task.Delay(50, Token); // A wrong start would run on the thread pool.
        var startsBefore = _fixture.Processes.Starts;
        old.Exit();
        await _fixture.WaitForStart(1);

        // Assert
        startsBefore.ShouldBe([1]);
        _fixture.Processes.Starts.ShouldBe([1, 1]);
    }

    [Test]
    public async Task Run_StartsNewAgent_WhenOldAgentOfReusedSessionOutlivesExitLimit()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA());
        _fixture.Start();
        var old = await _fixture.WaitForStart(1);
        old.IgnoreTerminate();

        // Act
        _fixture.Sessions.Read(new SessionReading(1, SidB, IsActiveConsole: true, SessionLockState.Unlocked));
        var limit = await _fixture.PassDelay();
        await _fixture.WaitForStart(1);

        // Assert
        limit.ShouldBe(5);
        _fixture.Processes.Starts.ShouldBe([1, 1]);
    }

    [Test]
    public async Task Run_EndsAllAgentsAndReturns_WhenCancelled()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA(), ChildB());
        _fixture.Start();
        FakeAgentProcess[] agents = [await _fixture.WaitForStart(1), await _fixture.WaitForStart(2)];

        // Act
        await _fixture.Stop();

        // Assert
        agents.ShouldAllBe(agent => agent.IsTerminated && agent.IsDisposed);
        _fixture.Running.IsCompletedSuccessfully.ShouldBeTrue();
    }

    [Test]
    public async Task Run_ReturnsAfterFiveSeconds_WhenAgentIgnoresEnd()
    {
        // Arrange
        _fixture.Sessions.Read(ChildA());
        _fixture.Start();
        var agent = await _fixture.WaitForStart(1);
        agent.IgnoreTerminate();

        // Act
        await _fixture.Cancel();
        var limit = await _fixture.PassDelay();
        await _fixture.WaitForEnd();

        // Assert
        limit.ShouldBe(5);
        agent.IsDisposed.ShouldBeTrue();
    }

    [Test]
    public async Task Run_Throws_WhenSupervisionOfOneSessionThrows()
    {
        // Arrange
        _fixture.Sessions.Read(ChildB());
        _fixture.Start();
        var other = await _fixture.WaitForStart(2);
        _fixture.Processes.Throw(1, new InvalidOperationException("boom"));

        // Act
        _fixture.Sessions.Read(ChildA(), ChildB());
        var exception = await Should.ThrowAsync<InvalidOperationException>(_fixture.WaitForEnd);

        // Assert
        exception.Message.ShouldBe("boom");
        other.IsTerminated.ShouldBeTrue();
        other.IsDisposed.ShouldBeTrue();
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private async Task<IReadOnlyList<double>> ExitRepeatedly(int count)
    {
        List<double> delays = [];
        for (var i = 0; i < count; i++)
        {
            var agent = await _fixture.WaitForStart(1);
            agent.Exit();
            delays.Add(await _fixture.PassDelay());
        }

        return delays;
    }
}
