namespace GameOver.Windows.IntegrationTests.Support;

internal sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gameover-storage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(string name) => System.IO.Path.Combine(Path, name);

    public string CreateFolderWithFile(string name)
    {
        var folder = Combine(name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(System.IO.Path.Combine(folder, $"{name}.txt"), "x");
        return folder;
    }

    // Removes a junction without following it.
    public void Dispose() => Directory.Delete(Path, true);
}
