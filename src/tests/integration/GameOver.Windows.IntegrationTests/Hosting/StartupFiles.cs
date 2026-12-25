using GameOver.Windows.Application.Storage;
using GameOver.Windows.Service.Hosting;

namespace GameOver.Windows.IntegrationTests.Hosting;

// A substituted file system whose data root is a verified directory, so host tests run without elevation.
internal sealed class StartupFiles
{
    private readonly string _dataRoot;

    public StartupFiles(ServiceHostPaths paths)
    {
        _dataRoot = paths.DataRoot;
        Files = Substitute.For<IFileSystem>();
        Files.GetAttributes(_dataRoot).Returns(FileAttributes.Directory);
        UseSecurity(new FolderSecurity(OwnerIsTrusted: true, IsProtected: true));
    }

    public IFileSystem Files { get; }

    public string LockFile => Path.Combine(_dataRoot, "service.lock");

    public void UseSecurity(FolderSecurity security) => Files.GetFolderSecurity(_dataRoot).Returns(security);
}
