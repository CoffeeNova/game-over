using System.Runtime.InteropServices;
using GameOver.Windows.Application.Agents;
using GameOver.Windows.Infrastructure.Agents;
using GameOver.Windows.IntegrationTests.Support;
using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Windows.IntegrationTests.Agents;

public partial class LeftoverAgentsTests
{
    private FakeLogger<LeftoverAgents> _logger = null!;
    private TempFolder _installed = null!;
    private TempFolder _other = null!;

    [SetUp]
    public void SetUp()
    {
        _installed = new TempFolder();
        _other = new TempFolder();
        _logger = new FakeLogger<LeftoverAgents>();
    }

    [TearDown]
    public void TearDown()
    {
        _installed.Dispose();
        _other.Dispose();
    }

    [Test]
    public async Task EndAll_EndsOnlyExactPath_WhenCopyRunsFromAnotherFolder()
    {
        // Arrange
        using var agent = TestAgent.Start(_installed.Path);
        using var copy = TestAgent.Start(_other.Path);

        // Act
        await EndAll(agent.Path);

        // Assert
        Records.ShouldHaveSingleItem().GetStructuredStateValue("Count").ShouldBe("1");
        agent.Process.HasExited.ShouldBeTrue();
        copy.Process.HasExited.ShouldBeFalse();
    }

    [Test]
    public async Task EndAll_EndsAgent_WhenPathDiffersOnlyInCase()
    {
        // Arrange
        using var agent = TestAgent.Start(_installed.Path);

        // Act
        await EndAll(agent.Path.ToUpperInvariant());

        // Assert
        Records.ShouldHaveSingleItem().GetStructuredStateValue("Count").ShouldBe("1");
    }

    [TestCase(ShortPart.Folder)]
    [TestCase(ShortPart.FolderAndFile)]
    public async Task EndAll_EndsAgent_WhenStartedThroughShortPath(ShortPart part)
    {
        // Arrange
        var installed = TestAgent.Install(_installed.Path);
        using var agent = TestAgent.StartExisting(ShortPathOf(installed, part));

        // Act
        await EndAll(installed);

        // Assert
        Records.ShouldHaveSingleItem().GetStructuredStateValue("Count").ShouldBe("1");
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
        await EndAll(installed);

        // Assert
        Records.ShouldHaveSingleItem().GetStructuredStateValue("Count").ShouldBe("1");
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
        await EndAll(Path.Combine(link, TestAgent.FileName));

        // Assert
        Records.ShouldHaveSingleItem().GetStructuredStateValue("Count").ShouldBe("1");
        agent.Process.HasExited.ShouldBeTrue();
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private IReadOnlyList<FakeLogRecord> Records => _logger.Collector.GetSnapshot();

    private Task EndAll(string executable)
    {
        var leftovers = new LeftoverAgents(
            new WindowsRunningProcesses(),
            new WindowsExecutablePaths(),
            new AgentExecutable(executable),
            TimeProvider.System,
            _logger
        );
        return leftovers.EndAll(Token);
    }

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
