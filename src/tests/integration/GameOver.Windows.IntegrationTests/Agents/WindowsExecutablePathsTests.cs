using GameOver.Windows.Application.Agents;
using GameOver.Windows.Infrastructure.Agents;
using GameOver.Windows.IntegrationTests.Support;

namespace GameOver.Windows.IntegrationTests.Agents;

public class WindowsExecutablePathsTests
{
    private readonly WindowsExecutablePaths _paths = new();
    private TempFolder _folder = null!;

    [SetUp]
    public void SetUp() => _folder = new TempFolder();

    [TearDown]
    public void TearDown() => _folder.Dispose();

    [Test]
    public void Resolve_ReturnsSharingViolation_WhenFileIsLocked()
    {
        // Arrange
        var path = TestAgent.Install(_folder.Path);
        using var fileLock = File.OpenHandle(path, share: FileShare.None);

        // Act
        var result = _paths.Resolve(path);

        // Assert
        result.Value.ShouldBe(new PathUnresolvedError(32));
    }

    [Test]
    public void Resolve_ReturnsFileNotFound_WhenFileIsMissing()
    {
        // Act
        var result = _paths.Resolve(_folder.Combine(TestAgent.FileName));

        // Assert
        result.Value.ShouldBe(new PathUnresolvedError(2));
    }
}
