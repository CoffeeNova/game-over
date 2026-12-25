using GameOver.Windows.Application.Agents;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Windows.UnitTests.Agents;

public class LeftoverAgentsTests
{
    private const string Configured = @"C:\Link\agent\GameOver.Windows.Agent.exe";
    private const string Installed = @"C:\Programs\agent\GameOver.Windows.Agent.exe";
    private const string AgentName = "GameOver.Windows.Agent";

    private static readonly TimeSpan _waitLimit = TimeSpan.FromSeconds(5);
    private RecordingTimeProvider _time = null!;
    private FakeLogger<LeftoverAgents> _logger = null!;
    private IExecutablePaths _paths = null!;
    private IRunningProcesses _processes = null!;
    private LeftoverAgents _leftovers = null!;

    [SetUp]
    public void SetUp()
    {
        _time = new RecordingTimeProvider();
        _logger = new FakeLogger<LeftoverAgents>();
        _paths = Substitute.For<IExecutablePaths>();
        _paths.Resolve(Configured).Returns(new ResolvedPath(Installed));
        _processes = Substitute.For<IRunningProcesses>();
        _leftovers = new LeftoverAgents(_processes, _paths, new AgentExecutable(Configured), _time, _logger);
    }

    [TestCase(AgentName, Installed)]
    [TestCase("GAMEOVER.WINDOWS.AGENT", @"c:\programs\AGENT\gameover.windows.agent.exe")]
    [TestCase("GAMEOV~1", Installed)]
    public async Task EndAll_EndsProcess_WhenItRunsInstalledAgent(string name, string path)
    {
        // Arrange
        using var agent = Running(name, new ProcessPath(path));

        // Act
        await EndAll(agent);

        // Assert
        agent.Received(1).Terminate();
        var record = Records.ShouldHaveSingleItem();
        record.Level.ShouldBe(LogLevel.Information);
        record.GetStructuredStateValue("Count").ShouldBe("1");
    }

    [Test]
    public async Task EndAll_KeepsProcess_WhenItRunsFromAnotherFolder()
    {
        // Arrange
        using var copy = Running(AgentName, new ProcessPath(@"C:\Users\Child\GameOver.Windows.Agent.exe"));

        // Act
        await EndAll(copy);

        // Assert
        copy.DidNotReceive().Terminate();
        Records.ShouldBeEmpty();
    }

    [Test]
    public async Task EndAll_DoesNotOpenProcess_WhenNameDiffers()
    {
        // Arrange
        using var other = Running("explorer", new ProcessPath(Installed));

        // Act
        await EndAll(other);

        // Assert
        other.DidNotReceive().ReadPath();
        other.DidNotReceive().Terminate();
    }

    [Test]
    public async Task EndAll_LogsNothing_WhenProcessHasExited()
    {
        // Arrange
        using var agent = Running(AgentName, new ProcessExited());

        // Act
        await EndAll(agent);

        // Assert
        agent.DidNotReceive().Terminate();
        Records.ShouldBeEmpty();
    }

    [Test]
    public async Task EndAll_LogsNothing_WhenRefusedProcessIsExiting()
    {
        // Arrange
        using var agent = Running(AgentName, new ProcessRefusedError(5));

        // Act
        await EndAll(agent);

        // Assert
        agent.DidNotReceive().Terminate();
        Records.ShouldBeEmpty();
    }

    [Test]
    public async Task EndAll_WarnsWithFirstError_WhenEndIsRefused()
    {
        // Arrange
        using var agent = Running(AgentName, new ProcessPath(Installed));
        agent.Terminate().Returns(new ProcessRefusedError(5));
        agent.WaitForExit(Arg.Any<CancellationToken>()).Returns(new ProcessRefusedError(6));

        // Act
        await EndAll(agent);

        // Assert
        var warning = Records.ShouldHaveSingleItem();
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.GetStructuredStateValue("Win32Error").ShouldBe("5");
    }

    [Test]
    public async Task EndAll_WarnsAfterFiveSeconds_WhenEndedAgentStillRuns()
    {
        // Arrange
        using var agent = Running(AgentName, new ProcessPath(Installed));
        agent.WaitForExit(Arg.Any<CancellationToken>()).Returns(call => NeverExits(call.Arg<CancellationToken>()));

        // Act
        var ending = EndAll(agent);
        var limit = await _time.WaitForDelay(Token);
        _time.Advance(limit);
        await ending;

        // Assert
        limit.ShouldBe(TimeSpan.FromSeconds(5));
        var warning = Records.ShouldHaveSingleItem();
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.Message.ShouldContain("still running");
    }

    [Test]
    public async Task EndAll_ComparesConfiguredPath_WhenItCannotBeResolved()
    {
        // Arrange
        _paths.Resolve(Configured).Returns(new PathUnresolvedError(32));
        using var agent = Running(AgentName, new ProcessPath(Configured));

        // Act
        await EndAll(agent);

        // Assert
        agent.Received(1).Terminate();
        Records.Select(record => record.Level).ShouldBe([LogLevel.Warning, LogLevel.Information]);
        Records[0].GetStructuredStateValue("Win32Error").ShouldBe("32");
    }

    [Test]
    public async Task EndAll_ThrowsAndDisposesProcesses_WhenCancelled()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        using var agent = Running(AgentName, new ProcessPath(Installed));
        using var other = Running("explorer", new ProcessExited());
        agent.WaitForExit(Arg.Any<CancellationToken>()).Returns(call => NeverExits(call.Arg<CancellationToken>()));
        _processes.List().Returns([agent, other]);

        // Act
        var ending = _leftovers.EndAll(cancellation.Token);
        await cancellation.CancelAsync();

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(() => ending.WaitAsync(_waitLimit, Token));
        agent.Received(1).Dispose();
        other.Received(1).Dispose();
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private IReadOnlyList<FakeLogRecord> Records => _logger.Collector.GetSnapshot();

    private Task EndAll(IRunningProcess process)
    {
        _processes.List().Returns([process]);
        return _leftovers.EndAll(Token).WaitAsync(_waitLimit, Token);
    }

    private static IRunningProcess Running(string name, ReadProcessPathResult path)
    {
        var process = Substitute.For<IRunningProcess>();
        process.Name.Returns(name);
        process.ReadPath().Returns(path);
        process.Terminate().Returns(new ProcessTerminated());
        process.WaitForExit(Arg.Any<CancellationToken>()).Returns(new ProcessExited());
        return process;
    }

    private static async Task<WaitForProcessResult> NeverExits(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return new ProcessExited();
    }
}
