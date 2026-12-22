using GameOver.Windows.Application.Storage;

namespace GameOver.Windows.Application.Bootstrap;

// Used before the container exists: by service startup and by the developer install script.
public static class DataRootProtections
{
    public static IDataRootProtection Create(IFileSystem files) => new DataRootProtection(files);
}
