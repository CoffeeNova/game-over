using GameOver.Shared.Theming.Tokens;

namespace GameOver.Shared.Theming.Themes;

internal sealed record Theme(string Id, IReadOnlyList<ThemeToken> Tokens);

internal sealed record ThemeToken(TokenDefinition Definition, TokenValue Value);
