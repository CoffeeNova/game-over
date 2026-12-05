namespace GameOver.Shared.Theming.Tokens;

/// <summary>A token every theme must define, for example <c>color.on-surface</c> of type <see cref="TokenType.Color"/>.</summary>
internal sealed record TokenDefinition(string Name, TokenType Type)
{
    /// <summary>CSS custom property name: <c>color.on-surface</c> becomes <c>--color-on-surface</c>.</summary>
    public string CssName => "--" + Name.Replace('.', '-');

    /// <summary>Avalonia resource key: <c>color.on-surface</c> becomes <c>ColorOnSurface</c>.</summary>
    public string ResourceKey =>
        string.Concat(Name.Split(['.', '-']).Select(segment => char.ToUpperInvariant(segment[0]) + segment[1..]));
}
