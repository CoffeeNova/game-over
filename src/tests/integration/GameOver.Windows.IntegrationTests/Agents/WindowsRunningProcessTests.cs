using System.Diagnostics;
using GameOver.Windows.Application.Agents;
using GameOver.Windows.Infrastructure.Agents;
using GameOver.Windows.IntegrationTests.Support;

namespace GameOver.Windows.IntegrationTests.Agents;

public class WindowsRunningProcessTests
{
    private TempFolder _folder = null!;
    private TestAgent _agent = null!;
    private WindowsRunningProcess _process = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = new TempFolder();
        _agent = TestAgent.Start(_folder.Path);
        _process = new WindowsRunningProcess(Process.GetProcessById(_agent.Process.Id));
    }

    [TearDown]
    public void TearDown()
    {
        _process.Dispose();
        _agent.Dispose();
        _folder.Dispose();
    }

    [Test]
    public async Task ReadPath_ReturnsExited_WhenProcessHasExited()
    {
        // Arrange
        await EndAgent();

        // Act
        var result = _process.ReadPath();

        // Assert
        result.Value.ShouldBeOfType<ProcessExited>();
    }

    [Test]
    public async Task WaitForExit_ReturnsExited_WhenProcessHasExited()
    {
        // Arrange
        await EndAgent();

        // Act
        var result = await _process.WaitForExit(Token);

        // Assert
        result.Value.ShouldBeOfType<ProcessExited>();
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private async Task EndAgent()
    {
        _agent.Process.Kill();
        await _agent.Process.WaitForExitAsync(Token);
    }
}
