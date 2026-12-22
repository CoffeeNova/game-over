using GameOver.Windows.Application.Security;
using GameOver.Windows.Application.Storage;
using GameOver.Windows.Infrastructure.Security;
using GameOver.Windows.Infrastructure.Storage;

namespace GameOver.Windows.Infrastructure.Bootstrap;

// Adapters needed before the container exists.
public static class StartupAdapters
{
    public static IRedirectionGuard CreateRedirectionGuard() => new RedirectionGuard();

    public static IFileSystem CreateFileSystem() => new WindowsFileSystem();

    public static IKnownFolders CreateKnownFolders() => new WindowsKnownFolders();
}
