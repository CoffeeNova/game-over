namespace GameOver.Shared.Theming.Themes;

// The order is the property order in the JSON schema and in error messages.
internal static class ShadowProperties
{
    public const string X = "x";
    public const string Y = "y";
    public const string Blur = "blur";
    public const string Spread = "spread";
    public const string Color = "color";

    public static IReadOnlyList<string> Lengths { get; } = [X, Y, Blur, Spread];

    public static IReadOnlyList<string> All { get; } = [.. Lengths, Color];
}
