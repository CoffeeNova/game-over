using System.Text;

namespace GameOver.Shared.Theming.Cli;

internal sealed class ThemeFiles : IThemeFiles
{
    private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public bool FolderExists(string path) => Directory.Exists(path);

    public void CreateFolder(string path) => Directory.CreateDirectory(path);

    public IReadOnlyList<string> List(string folder, string pattern) => Directory.GetFiles(folder, pattern);

    public string Read(string path) => File.ReadAllText(path);

    public void Write(string path, string text) => File.WriteAllText(path, text, _utf8);

    public void Delete(string path) => File.Delete(path);
}
