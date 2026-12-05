namespace GameOver.Shared.Theming;

/// <summary>
/// Error codes reported by the theme generator and <see cref="Themes.ThemeLoader"/>. They are a public contract: they
/// appear in build output and are documented in <c>docs/architecture/theming.md</c>. Never renumber or reuse a code.
/// </summary>
internal static class ThemeErrorCodes
{
    /// <summary>Generator called with wrong arguments.</summary>
    public const string UsageError = "THEME000";

    /// <summary>Invalid JSON, including comments and trailing commas.</summary>
    public const string InvalidJson = "THEME001";

    /// <summary>Wrong top-level structure: missing <c>tokens</c> object or unknown property.</summary>
    public const string InvalidStructure = "THEME002";

    /// <summary>Catalog token missing from the theme.</summary>
    public const string MissingToken = "THEME003";

    /// <summary>Token not in the catalog.</summary>
    public const string UnknownToken = "THEME004";

    /// <summary>Wrong JSON type for the token.</summary>
    public const string WrongType = "THEME005";

    /// <summary>Invalid value: bad hex, negative size, unknown weight, unsafe font name, malformed shadow.</summary>
    public const string InvalidValue = "THEME006";

    /// <summary>Duplicate key.</summary>
    public const string DuplicateKey = "THEME007";

    /// <summary>Invalid theme ID (file name).</summary>
    public const string InvalidThemeId = "THEME008";
}
