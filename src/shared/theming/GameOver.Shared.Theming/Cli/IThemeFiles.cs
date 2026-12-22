namespace GameOver.Shared.Theming.Cli;

internal interface IThemeFiles
{
    bool FolderExists(string path);

    void CreateFolder(string path);

    IReadOnlyList<string> List(string folder, string pattern);

    string Read(string path);

    void Write(string path, string text);

    void Delete(string path);
}
