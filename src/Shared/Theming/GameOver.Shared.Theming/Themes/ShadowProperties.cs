namespace GameOver.Shared.Theming.Themes;

/// <summary>JSON property names of a shadow token value in a theme file.</summary>
internal static class ShadowProperties
{
    public const string X = "x";
    public const string Y = "y";
    public const string Blur = "blur";
    public const string Spread = "spread";
    public const string Color = "color";

    /// <summary>Properties holding a length in pixels, in file order.</summary>
    public static IReadOnlyList<string> Lengths { get; } = [X, Y, Blur, Spread];

    /// <summary>Every property, in file order.</summary>
    public static IReadOnlyList<string> All { get; } = [.. Lengths, Color];
}
