using System.Diagnostics;
using System.Security.Principal;
using GameOver.Windows.Application.Agents;
using GameOver.Windows.Infrastructure.Agents;
using GameOver.Windows.IntegrationTests.Support;

namespace GameOver.Windows.IntegrationTests.Agents;

public class WindowsAgentProcessesTests
{
    private readonly WindowsAgentProcesses _processes = new();
    private TempFolder _installed = null!;
    private TempFolder _other = null!;

    [SetUp]
    public void SetUp()
    {
        _installed = new TempFolder();
        _other = new TempFolder();
    }

    [TearDown]
    public void TearDown()
    {
        _installed.Dispose();
        _other.Dispose();
    }

    [Test]
    public void Start_ReturnsStartFailed_WhenProcessIsNotLocalSystem()
    {
        // Arrange
        using var identity = WindowsIdentity.GetCurrent();
        using var current = Process.GetCurrentProcess();
        Assume.That(identity.IsSystem, Is.False);
        Assume.That(current.SessionId, Is.Not.Zero);

        // Act
        var result = _processes.Start(_installed.Combine(TestAgent.FileName), current.SessionId);

        // Assert
        result.Value.ShouldBe(new AgentStartFailedError(AgentStartStep.ReadUserToken, 1314));
    }

    [Test]
    public async Task EndAll_EndsOnlyExactPath_WhenCopyRunsFromAnotherFolder()
    {
        // Arrange
        using var agent = TestAgent.Start(_installed.Path);
        using var copy = TestAgent.Start(_other.Path);

        // Act
        var result = await _processes.EndAll(agent.Path, Token);

        // Assert
        result.ShouldBe(new EndedAgents(1, 0));
        agent.Process.HasExited.ShouldBeTrue();
        copy.Process.HasExited.ShouldBeFalse();
    }

    [Test]
    public async Task EndAll_EndsAgent_WhenPathDiffersOnlyInCase()
    {
        // Arrange
        using var agent = TestAgent.Start(_installed.Path);

        // Act
        var result = await _processes.EndAll(agent.Path.ToUpperInvariant(), Token);

        // Assert
        result.ShouldBe(new EndedAgents(1, 0));
    }

    [Test]
    public async Task EndAll_ReturnsZero_WhenNoAgentRuns()
    {
        // Act
        var result = await _processes.EndAll(_installed.Combine(TestAgent.FileName), Token);

        // Assert
        result.ShouldBe(new EndedAgents(0, 0));
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;
}
