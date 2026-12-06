using GameOver.Shared.Theming.Themes;

namespace GameOver.Shared.Theming.UnitTests.Themes;

internal static class RepositoryThemes
{
    public static Theme Load(string themeId)
    {
        var json = File.ReadAllText(Path.Combine(SourcePaths.ThemesDirectory, $"{themeId}.json"));
        return ThemeLoader.Load(themeId, json).Value.ShouldBeOfType<Theme>();
    }
}
