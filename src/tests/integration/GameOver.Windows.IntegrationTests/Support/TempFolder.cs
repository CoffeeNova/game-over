using GameOver.Windows.Infrastructure.Storage;

namespace GameOver.Windows.IntegrationTests.Support;

// Dispose uses the link-safe deletion, so folders with a protected ACL, a foreign owner, or junctions are removable.
internal sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gameover-storage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(string name) => System.IO.Path.Combine(Path, name);

    public string[] Asides() => Directory.GetFileSystemEntries(Path, "GameOver.removed-*");

    public string CreateFolderWithFile(string name)
    {
        var folder = Combine(name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(System.IO.Path.Combine(folder, $"{name}.txt"), "x");
        return folder;
    }

    public void Dispose() => LinkSafeDeletion.DeleteTree(Path);
}
