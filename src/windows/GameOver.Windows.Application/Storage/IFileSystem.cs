namespace GameOver.Windows.Application.Storage;

public interface IFileSystem
{
    /// <summary>Attributes of the entry itself, never of a link's target; null when nothing exists at the path.</summary>
    FileAttributes? GetAttributes(string path);

    FolderSecurity GetFolderSecurity(string path);

    void CreateFolder(string path);

    /// <summary>Creates the folder with its final permissions: full control for SYSTEM and Administrators only.</summary>
    void CreateProtectedFolder(string path);

    /// <summary>
    /// Opens or creates a file that nobody else can open until the result is disposed; null when it is in use.
    /// </summary>
    IDisposable? OpenExclusively(string path);
}
