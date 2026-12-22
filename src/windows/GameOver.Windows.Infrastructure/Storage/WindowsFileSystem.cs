using GameOver.Windows.Application.Storage;

namespace GameOver.Windows.Infrastructure.Storage;

internal sealed class WindowsFileSystem : IFileSystem
{
    private const int ErrorSharingViolation = unchecked((int)0x80070020);

    public FileAttributes? GetAttributes(string path)
    {
        try
        {
            return File.GetAttributes(path);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    public FolderSecurity GetFolderSecurity(string path)
    {
        var security = new DirectoryInfo(path).GetAccessControl();
        return new FolderSecurity(ProtectedAcl.HasTrustedOwner(security), ProtectedAcl.IsProtected(security));
    }

    public void CreateFolder(string path) => Directory.CreateDirectory(path);

    // Also applies the ACL to every missing parent it creates.
    public void CreateProtectedFolder(string path) => new DirectoryInfo(path).Create(ProtectedAcl.CreateRootSecurity());

    public IDisposable? OpenExclusively(string path)
    {
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException exception) when (exception.HResult == ErrorSharingViolation)
        {
            return null;
        }
    }
}
