namespace GameOver.Shared.Theming.Themes;

/// <summary>One problem in a theme file. <see cref="Token"/> is null for file-level problems.</summary>
internal sealed record ThemeIssue(string Code, string? Token, string Message);

/// <summary>
/// Expected failure of <see cref="ThemeLoader.Load"/>. Not an <c>IError</c>: that marker lives in the server building
/// blocks, which shared projects may not reference (ADR-0014).
/// </summary>
internal sealed record ThemeValidationError(IReadOnlyList<ThemeIssue> Issues);

internal union ThemeLoadResult(Theme, ThemeValidationError);
