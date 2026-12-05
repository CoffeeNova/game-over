using System.Diagnostics;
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
        var options = ParseOptions(args);
        if (options is null)
            return Fail(error, Usage);

        Func<Theme, string>? emit = options.Format switch
        {
            CssFormat => CssEmitter.Emit,
            AxamlFormat => AxamlEmitter.Emit,
            _ => null,
        };
        if (emit is null)
            return Fail(error, $"Unknown format '{options.Format}'. {Usage}");

        if (!Directory.Exists(options.Themes))
            return Fail(error, $"Themes directory '{options.Themes}' does not exist.");

        var themes = LoadThemes(options.Themes, error);
        if (themes is null)
            return InvalidTheme;

        Directory.CreateDirectory(options.Output);
        HashSet<string> written = [with(StringComparer.OrdinalIgnoreCase)];
        foreach (var theme in themes)
        {
            var path = Path.Combine(options.Output, $"{theme.Id}.{options.Format}");
            File.WriteAllText(path, emit(theme), _utf8);
            written.Add(Path.GetFullPath(path));
        }

        foreach (var stale in Directory.GetFiles(options.Output, $"*.{options.Format}"))
        {
            if (!written.Contains(Path.GetFullPath(stale)))
                File.Delete(stale);
        }

        return Success;
    }

    private static List<Theme>? LoadThemes(string directory, TextWriter error)
    {
        var files = Directory
            .GetFiles(directory, "*.json")
            .Where(file =>
                !string.Equals(Path.GetFileName(file), ThemeFile.SchemaFileName, StringComparison.OrdinalIgnoreCase)
            )
            .Order(StringComparer.Ordinal);

        List<Theme> themes = [];
        var valid = true;
        foreach (var file in files)
        {
            var result = ThemeLoader.Load(Path.GetFileNameWithoutExtension(file), File.ReadAllText(file));
            var theme = result switch
            {
                Theme loaded => loaded,
                ThemeValidationError invalid => Report(file, invalid, error),
                null => throw new UnreachableException(),
            };

            if (theme is null)
                valid = false;
            else
                themes.Add(theme);
        }

        return valid ? themes : null;
    }

    private static Theme? Report(string file, ThemeValidationError invalid, TextWriter error)
    {
        foreach (var issue in invalid.Issues)
        {
            var token = issue.Token is null ? "" : $"{issue.Token}: ";
            error.WriteLine($"{file}: error {issue.Code}: {token}{issue.Message}");
        }

        return null;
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
