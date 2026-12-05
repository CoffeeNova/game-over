using GameOver.Shared.Theming.Tokens;

namespace GameOver.Shared.Theming.UnitTests.Themes;

/// <summary>Builds theme JSON that is valid for the current catalog, with targeted changes per test.</summary>
internal sealed class ThemeJsonBuilder
{
    private readonly List<KeyValuePair<string, string>> _tokens;
    private readonly List<KeyValuePair<string, string>> _topLevel = [];

    public ThemeJsonBuilder()
    {
        _tokens = [.. TokenCatalog.Tokens.Select(token => KeyValuePair.Create(token.Name, ValidValue(token.Type)))];
    }

    public ThemeJsonBuilder With(string name, string rawJson)
    {
        _tokens.RemoveAll(token => token.Key == name);
        _tokens.Add(KeyValuePair.Create(name, rawJson));
        return this;
    }

    public ThemeJsonBuilder WithDuplicate(string name, string rawJson)
    {
        _tokens.Add(KeyValuePair.Create(name, rawJson));
        return this;
    }

    public ThemeJsonBuilder Without(string name)
    {
        _tokens.RemoveAll(token => token.Key == name);
        return this;
    }

    public ThemeJsonBuilder Reversed()
    {
        _tokens.Reverse();
        return this;
    }

    public ThemeJsonBuilder WithTopLevel(string name, string rawJson)
    {
        _topLevel.Add(KeyValuePair.Create(name, rawJson));
        return this;
    }

    public string Build()
    {
        var tokens = string.Join(",\n", _tokens.Select(token => $"    \"{token.Key}\": {token.Value}"));
        var topLevel = string.Concat(_topLevel.Select(property => $"  \"{property.Key}\": {property.Value},\n"));
        return $"{{\n{topLevel}  \"tokens\": {{\n{tokens}\n  }}\n}}\n";
    }

    private static string ValidValue(TokenType type) =>
        type switch
        {
            TokenType.Color => "\"#112233\"",
            TokenType.Dimension => "8",
            TokenType.Radius => "4",
            TokenType.FontFamily => "[\"Arial\", \"sans-serif\"]",
            TokenType.FontWeight => "400",
            TokenType.Shadow => """{ "x": 0, "y": 1, "blur": 3, "spread": 0, "color": "#00000033" }""",
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };
}
