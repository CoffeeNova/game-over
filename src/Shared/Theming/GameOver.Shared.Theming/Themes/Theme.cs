using GameOver.Shared.Theming.Tokens;

namespace GameOver.Shared.Theming.Themes;

/// <summary>A validated theme; <see cref="Tokens"/> holds every catalog token in catalog order.</summary>
internal sealed record Theme(string Id, IReadOnlyList<ThemeToken> Tokens);

internal sealed record ThemeToken(TokenDefinition Definition, TokenValue Value);
