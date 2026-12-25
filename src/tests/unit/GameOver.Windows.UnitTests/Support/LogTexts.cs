using Microsoft.Extensions.Logging.Testing;

namespace GameOver.Windows.UnitTests.Support;

internal static class LogTexts
{
    public static IEnumerable<string> Of(FakeLogRecord record) =>
        [
            record.Message,
            record.Exception?.ToString() ?? string.Empty,
            .. record.StructuredState?.Select(value => value.Value ?? string.Empty) ?? [],
        ];
}
