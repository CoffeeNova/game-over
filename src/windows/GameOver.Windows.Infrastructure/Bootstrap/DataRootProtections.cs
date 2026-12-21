using GameOver.Windows.Application.Storage;
using GameOver.Windows.Infrastructure.Storage;

namespace GameOver.Windows.Infrastructure.Bootstrap;

// Used before the container exists: by service startup and by the developer install script.
public static class DataRootProtections
{
    public static IDataRootProtection Create() => new DataRootProtection();
}
