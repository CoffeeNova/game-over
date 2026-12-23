using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using GameOver.Windows.Application.Agents;
using GameOver.Windows.Infrastructure.Agents;
using GameOver.Windows.IntegrationTests.Support;

namespace GameOver.Windows.IntegrationTests.Agents;

public partial class WindowsAgentProcessesTests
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
        result.Ended.ShouldBe(1);
        result.Failures.ShouldBeEmpty();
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
        result.Ended.ShouldBe(1);
        result.Failures.ShouldBeEmpty();
    }

    [TestCase(ShortPart.Folder)]
    [TestCase(ShortPart.FolderAndFile)]
    public async Task EndAll_EndsAgent_WhenStartedThroughShortPath(ShortPart part)
    {
        // Arrange
        var installed = TestAgent.Install(_installed.Path);
        using var agent = TestAgent.StartExisting(ShortPathOf(installed, part));

        // Act
        var result = await _processes.EndAll(installed, Token);

        // Assert
        result.Ended.ShouldBe(1);
        agent.Process.HasExited.ShouldBeTrue();
    }

    [Test]
    public async Task EndAll_EndsAgent_WhenStartedThroughJunction()
    {
        // Arrange
        var installed = TestAgent.Install(_installed.Path);
        var link = _other.Combine("link");
        await Links.CreateAsAdministrator(link, _installed.Path, Token);
        using var agent = TestAgent.StartExisting(Path.Combine(link, TestAgent.FileName));

        // Act
        var result = await _processes.EndAll(installed, Token);

        // Assert
        result.Ended.ShouldBe(1);
        agent.Process.HasExited.ShouldBeTrue();
    }

    [Test]
    public async Task EndAll_EndsAgent_WhenInstalledPathGoesThroughJunction()
    {
        // Arrange
        using var agent = TestAgent.Start(_installed.Path);
        var link = _other.Combine("link");
        await Links.CreateAsAdministrator(link, _installed.Path, Token);

        // Act
        var result = await _processes.EndAll(Path.Combine(link, TestAgent.FileName), Token);

        // Assert
        result.Ended.ShouldBe(1);
        agent.Process.HasExited.ShouldBeTrue();
    }

    [Test]
    public async Task EndAll_EndsAgent_WhenInstalledFileIsLocked()
    {
        // Arrange
        using var agent = TestAgent.Start(_installed.Path);
        using var fileLock = File.OpenHandle(agent.Path, share: FileShare.None);

        // Act
        var result = await _processes.EndAll(agent.Path, Token);

        // Assert
        result.Ended.ShouldBe(1);
        agent.Process.HasExited.ShouldBeTrue();
    }

    [Test]
    public async Task EndAll_ReturnsZero_WhenNoAgentRuns()
    {
        // Act
        var result = await _processes.EndAll(_installed.Combine(TestAgent.FileName), Token);

        // Assert
        result.Ended.ShouldBe(0);
        result.Failures.ShouldBeEmpty();
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    // Inconclusive on a volume without short names.
    private static string ShortPathOf(string path, ShortPart part)
    {
        var buffer = new char[1024];
        var length = GetShortPathName(path, buffer, buffer.Length);
        var shortPath = new string(buffer, 0, length);
        Assume.That(Path.GetFileName(shortPath), Does.Contain("~"));
        return part == ShortPart.FolderAndFile
            ? shortPath
            : Path.Combine(Path.GetDirectoryName(shortPath)!, Path.GetFileName(path));
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetShortPathNameW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetShortPathName(string path, [Out] char[] buffer, int length);

    public enum ShortPart
    {
        Folder,
        FolderAndFile,
    }
}
