namespace GameOver.Shared.Theming.Tokens;

/// <summary>
/// The single source of truth for token names and types (docs/architecture/theming.md). Every theme defines exactly
/// these tokens; the order here is the order of the generated output and the JSON schema.
/// </summary>
internal static class TokenCatalog
{
    public static IReadOnlyList<TokenDefinition> Tokens { get; } =
    [
        Color("color.background"),
        Color("color.on-background"),
        Color("color.surface"),
        Color("color.on-surface"),
        Color("color.surface-variant"),
        Color("color.on-surface-variant"),
        Color("color.accent"),
        Color("color.on-accent"),
        Color("color.success"),
        Color("color.on-success"),
        Color("color.warning"),
        Color("color.on-warning"),
        Color("color.danger"),
        Color("color.on-danger"),
        Color("color.outline"),
        Color("color.focus"),
        Color("color.scrim"),
        Dimension("space.1"),
        Dimension("space.2"),
        Dimension("space.3"),
        Dimension("space.4"),
        Dimension("space.5"),
        Dimension("space.6"),
        Dimension("space.7"),
        Radius("radius.sm"),
        Radius("radius.md"),
        Radius("radius.lg"),
        Radius("radius.full"),
        new("font.family.base", TokenType.FontFamily),
        .. FontRole("body"),
        .. FontRole("label"),
        .. FontRole("title"),
        .. FontRole("display"),
        new("elevation.1", TokenType.Shadow),
        new("elevation.2", TokenType.Shadow),
    ];

    private static TokenDefinition Color(string name) => new(name, TokenType.Color);

    private static TokenDefinition Dimension(string name) => new(name, TokenType.Dimension);

    private static TokenDefinition Radius(string name) => new(name, TokenType.Radius);

    private static TokenDefinition[] FontRole(string role) =>
        [
            new($"font.{role}.size", TokenType.Dimension),
            new($"font.{role}.weight", TokenType.FontWeight),
            new($"font.{role}.line-height", TokenType.Dimension),
        ];
}
