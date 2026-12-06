namespace GameOver.Shared.Theming.Themes;

internal sealed record ThemeIssue(string Code, string? Token, string Message);

// Not an IError: that marker lives in the server building blocks, which shared projects may not reference (ADR-0014).
internal sealed record ThemeValidationError(IReadOnlyList<ThemeIssue> Issues);

internal union ThemeLoadResult(Theme, ThemeValidationError);
