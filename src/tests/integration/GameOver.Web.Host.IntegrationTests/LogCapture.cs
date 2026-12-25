using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Web.Host.IntegrationTests;

internal static class LogCapture
{
    public static bool IsFrom(FakeLogRecord record, string category) =>
        record.Category?.StartsWith(category, StringComparison.Ordinal) == true;

    public static IEnumerable<string> Texts(FakeLogRecord record) =>
        [
            record.Message,
            record.Exception?.ToString() ?? string.Empty,
            .. (record.StructuredState ?? []).Select(pair => pair.Value ?? string.Empty),
            .. record.Scopes.SelectMany(ScopeTexts),
        ];

    private static IEnumerable<string> ScopeTexts(object? scope) =>
        scope is IEnumerable<KeyValuePair<string, object?>> pairs
            ? [scope.ToString() ?? string.Empty, .. pairs.Select(pair => pair.Value?.ToString() ?? string.Empty)]
            : [scope?.ToString() ?? string.Empty];
}
