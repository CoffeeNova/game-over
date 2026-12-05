namespace GameOver.Shared.Theming.Tokens;

internal sealed record TokenDefinition(string Name, TokenType Type)
{
    public string CssName => "--" + Name.Replace('.', '-');

    public string ResourceKey =>
        string.Concat(Name.Split(['.', '-']).Select(segment => char.ToUpperInvariant(segment[0]) + segment[1..]));
}
