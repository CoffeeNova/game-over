namespace GameOver.Shared.Theming.Emitters;

/// <summary>Text that marks generated files and generator messages.</summary>
internal static class GeneratedNotice
{
    public const string GeneratorName = "GameOver.Shared.Theming";

    public static string ForTheme(string themeId) =>
        $"Generated from themes/{themeId}.json by {GeneratorName}. Do not edit.";
}
