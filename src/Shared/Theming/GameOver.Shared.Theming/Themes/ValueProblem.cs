using GameOver.Shared.Theming.Tokens;

namespace GameOver.Shared.Theming.Themes;

/// <summary>Why a token value was rejected. <see cref="ThemeLoader"/> attaches the token name.</summary>
internal sealed record ValueProblem(string Code, string Message)
{
    public static ValueProblem WrongType(string expected) =>
        new(ThemeErrorCodes.WrongType, $"Wrong JSON type; expected {expected}.");

    public static ValueProblem InvalidValue(string message) => new(ThemeErrorCodes.InvalidValue, message);
}

internal union TokenValueResult(TokenValue, ValueProblem);
