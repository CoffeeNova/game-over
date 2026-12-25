using GameOver.Shared.Theming.Emitters;
using GameOver.Shared.Theming.Themes;

namespace GameOver.Shared.Theming.Cli;

internal sealed class GeneratorCommand
{
    private const int Success = 0;
    private const int InvalidTheme = 1;
    private const int UsageError = 2;
    private const string ThemesOption = "--themes";
    private const string FormatOption = "--format";
    private const string OutputOption = "--out";
    private const string CssFormat = "css";
    private const string AxamlFormat = "axaml";
    private const string Usage =
        $"Usage: {ThemesOption} <directory> {FormatOption} {CssFormat}|{AxamlFormat} {OutputOption} <directory>";

    private readonly IThemeFiles _files;
    private readonly TextWriter _error;

    public GeneratorCommand(IThemeFiles files, TextWriter error)
    {
        _files = files;
        _error = error;
    }

    public int Run(IReadOnlyList<string> args)
    {
        if (ParseOptions(args) is not { } options)
            return Fail(Usage);

        if (EmitterFor(options.Format) is not { } emit)
            return Fail($"Unknown format '{options.Format}'. {Usage}");

        if (!_files.FolderExists(options.Themes))
            return Fail($"Themes directory '{options.Themes}' does not exist.");

        if (LoadThemes(options.Themes) is not { } themes)
            return InvalidTheme;

        WriteThemes(themes, emit, options);
        return Success;
    }

    private static Func<Theme, string>? EmitterFor(string format) =>
        format switch
        {
            CssFormat => CssEmitter.Emit,
            AxamlFormat => AxamlEmitter.Emit,
            _ => null,
        };

    private List<Theme>? LoadThemes(string directory)
    {
        var files = ListThemes(directory);
        List<Theme> themes = [];
        foreach (var file in files)
        {
            var result = ThemeLoader.Load(Path.GetFileNameWithoutExtension(file), _files.Read(file));
            if (result is Theme theme)
                themes.Add(theme);

            if (result is ThemeValidationError invalid)
                Report(file, invalid);
        }

        return themes.Count == files.Count ? themes : null;
    }

    private List<string> ListThemes(string directory) =>
        [
            .. _files
                .List(directory, "*.json")
                .Where(file =>
                    !string.Equals(Path.GetFileName(file), ThemeFile.SchemaFileName, StringComparison.OrdinalIgnoreCase)
                )
                .Order(StringComparer.Ordinal),
        ];

    private void Report(string file, ThemeValidationError invalid)
    {
        foreach (var issue in invalid.Issues)
        {
            var token = issue.Token is null ? string.Empty : $"{issue.Token}: ";
            // MSBuild canonical format ("origin: error CODE: text"): any other shape is not shown as a build error.
            _error.WriteLine($"{file}: error {issue.Code}: {token}{issue.Message}");
        }
    }

    private void WriteThemes(List<Theme> themes, Func<Theme, string> emit, Options options)
    {
        _files.CreateFolder(options.Output);
        HashSet<string> written = [with(StringComparer.OrdinalIgnoreCase)];
        foreach (var theme in themes)
        {
            var path = Path.GetFullPath(Path.Combine(options.Output, $"{theme.Id}.{options.Format}"));
            _files.Write(path, emit(theme));
            written.Add(path);
        }

        DeleteStaleFiles(options, written);
    }

    private void DeleteStaleFiles(Options options, HashSet<string> written)
    {
        var stale = _files
            .List(options.Output, $"*.{options.Format}")
            .Where(file => !written.Contains(Path.GetFullPath(file)));
        foreach (var file in stale)
            _files.Delete(file);
    }

    private static Options? ParseOptions(IReadOnlyList<string> args)
    {
        if (args.Count != 6)
            return null;

        Dictionary<string, string> values = [with(StringComparer.Ordinal)];
        for (var index = 0; index < args.Count; index += 2)
            values[args[index]] = args[index + 1];

        return
            values.Count == 3
            && values.TryGetValue(ThemesOption, out var themes)
            && values.TryGetValue(FormatOption, out var format)
            && values.TryGetValue(OutputOption, out var output)
            ? new Options(themes, format, output)
            : null;
    }

    private int Fail(string message)
    {
        _error.WriteLine($"{GeneratedNotice.GeneratorName}: error {ThemeErrorCodes.UsageError}: {message}");
        return UsageError;
    }

    private sealed record Options(string Themes, string Format, string Output);
}
