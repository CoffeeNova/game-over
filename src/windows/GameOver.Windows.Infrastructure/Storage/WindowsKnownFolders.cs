using GameOver.Windows.Application.Storage;

namespace GameOver.Windows.Infrastructure.Storage;

internal sealed class WindowsKnownFolders : IKnownFolders
{
    public string ProgramFiles => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
}
