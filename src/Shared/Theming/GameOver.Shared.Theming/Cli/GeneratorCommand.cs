using System.Text;
using GameOver.Shared.Theming.Emitters;
using GameOver.Shared.Theming.Themes;

namespace GameOver.Shared.Theming.Cli;

/// <summary>
/// <c>--themes &lt;dir&gt; --format css|axaml --out &lt;dir&gt;</c>: validates every theme in the directory, then writes
/// one file per theme and deletes stale files of that format. Errors use the MSBuild canonical format so that the
/// build shows them as errors. Exit codes: 0 success, 1 invalid theme (nothing written), 2 usage error.
/// </summary>
internal static class GeneratorCommand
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

    private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static int Run(IReadOnlyList<string> args, TextWriter error)
    {
        if (ParseOptions(args) is not { } options)
            return Fail(error, Usage);

        if (EmitterFor(options.Format) is not { } emit)
            return Fail(error, $"Unknown format '{options.Format}'. {Usage}");

        if (!Directory.Exists(options.Themes))
            return Fail(error, $"Themes directory '{options.Themes}' does not exist.");

        if (LoadThemes(options.Themes, error) is not { } themes)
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

    /// <summary>Returns every theme, or null when at least one is invalid; reports the issues of all files.</summary>
    private static List<Theme>? LoadThemes(string directory, TextWriter error)
    {
        var files = ThemeFiles(directory);
        List<Theme> themes = [];
        foreach (var file in files)
        {
            var result = ThemeLoader.Load(Path.GetFileNameWithoutExtension(file), File.ReadAllText(file));
            if (result is Theme theme)
                themes.Add(theme);

            if (result is ThemeValidationError invalid)
                Report(file, invalid, error);
        }

        return themes.Count == files.Count ? themes : null;
    }

    private static List<string> ThemeFiles(string directory) =>
        [
            .. Directory
                .GetFiles(directory, "*.json")
                .Where(file =>
                    !string.Equals(Path.GetFileName(file), ThemeFile.SchemaFileName, StringComparison.OrdinalIgnoreCase)
                )
                .Order(StringComparer.Ordinal),
        ];

    private static void Report(string file, ThemeValidationError invalid, TextWriter error)
    {
        foreach (var issue in invalid.Issues)
        {
            var token = issue.Token is null ? "" : $"{issue.Token}: ";
            error.WriteLine($"{file}: error {issue.Code}: {token}{issue.Message}");
        }
    }

    private static void WriteThemes(List<Theme> themes, Func<Theme, string> emit, Options options)
    {
        Directory.CreateDirectory(options.Output);
        HashSet<string> written = [with(StringComparer.OrdinalIgnoreCase)];
        foreach (var theme in themes)
        {
            var path = Path.GetFullPath(Path.Combine(options.Output, $"{theme.Id}.{options.Format}"));
            File.WriteAllText(path, emit(theme), _utf8);
            written.Add(path);
        }

        DeleteStaleFiles(options, written);
    }

    private static void DeleteStaleFiles(Options options, HashSet<string> written)
    {
        var stale = Directory
            .GetFiles(options.Output, $"*.{options.Format}")
            .Where(file => !written.Contains(Path.GetFullPath(file)));
        foreach (var file in stale)
            File.Delete(file);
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

    private static int Fail(TextWriter error, string message)
    {
        error.WriteLine($"{GeneratedNotice.GeneratorName}: error {ThemeErrorCodes.UsageError}: {message}");
        return UsageError;
    }

    private sealed record Options(string Themes, string Format, string Output);
}
