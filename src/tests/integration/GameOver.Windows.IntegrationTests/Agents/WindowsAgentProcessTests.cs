using GameOver.Windows.Infrastructure.Agents;
using GameOver.Windows.IntegrationTests.Support;
using Microsoft.Win32.SafeHandles;

namespace GameOver.Windows.IntegrationTests.Agents;

public class WindowsAgentProcessTests
{
    private static readonly TimeSpan _limit = TimeSpan.FromSeconds(5);
    private TempFolder _folder = null!;
    private TestAgent _agent = null!;
    private WindowsAgentProcess _process = null!;

    [SetUp]
    public async Task SetUp()
    {
        _folder = new TempFolder();
        _agent = await TestAgent.Start(_folder.Path, Token);
        _process = new WindowsAgentProcess(new SafeProcessHandle(_agent.Process.Handle, ownsHandle: false));
    }

    [TearDown]
    public void TearDown()
    {
        _process.Dispose();
        _agent.Dispose();
        _folder.Dispose();
    }

    [Test]
    public async Task WaitForExit_Completes_WhenProcessExits()
    {
        // Arrange
        var exit = _process.WaitForExit(Token);
        var completedBefore = exit.IsCompleted;

        // Act
        _agent.Process.StandardInput.Close();
        await exit.WaitAsync(_limit, Token);

        // Assert
        completedBefore.ShouldBeFalse();
        _agent.Process.HasExited.ShouldBeTrue();
    }

    [Test]
    public async Task WaitForExit_IsCancelled_WhenProcessStillRuns()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var exit = _process.WaitForExit(cancellation.Token);

        // Act
        await cancellation.CancelAsync();

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(() => exit.WaitAsync(_limit, Token));
        _agent.Process.HasExited.ShouldBeFalse();
    }

    [Test]
    public async Task Terminate_EndsProcess_WhenItRuns()
    {
        // Act
        _process.Terminate();

        // Assert
        await _process.WaitForExit(Token).WaitAsync(_limit, Token);
        _agent.Process.HasExited.ShouldBeTrue();
    }

    [Test]
    public async Task Terminate_DoesNotThrow_WhenProcessHasExited()
    {
        // Arrange
        _agent.Process.Kill();
        await _agent.Process.WaitForExitAsync(Token);

        // Act and Assert
        Should.NotThrow(_process.Terminate);
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;
}
