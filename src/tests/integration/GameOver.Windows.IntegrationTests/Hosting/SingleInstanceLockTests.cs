using GameOver.Windows.Infrastructure.Storage;
using GameOver.Windows.Service.Hosting;

namespace GameOver.Windows.IntegrationTests.Hosting;

public class SingleInstanceLockTests
{
    [Test]
    public void Acquire_Throws_WhenLockIsHeld()
    {
        // Arrange
        using var folders = new ServiceHostFolders();
        var dataRoot = folders.Paths.DataRoot;
        using var held = new FileStream(
            Path.Combine(dataRoot, "service.lock"),
            FileMode.OpenOrCreate,
            FileAccess.ReadWrite,
            FileShare.None
        );

        // Act
        var acquire = () => SingleInstanceLock.Acquire(new WindowsFileSystem(), dataRoot);

        // Assert
        acquire
            .ShouldThrow<InvalidOperationException>()
            .Message.ShouldBe("Another GameOver service instance is running.");
    }

    [Test]
    public void Acquire_Succeeds_WhenPreviousHolderDisposedTheLock()
    {
        // Arrange
        using var folders = new ServiceHostFolders();
        SingleInstanceLock.Acquire(new WindowsFileSystem(), folders.Paths.DataRoot).Dispose();

        // Act
        using var again = SingleInstanceLock.Acquire(new WindowsFileSystem(), folders.Paths.DataRoot);

        // Assert
        again.ShouldNotBeNull();
    }
}
