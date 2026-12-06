using System.Collections.Frozen;

namespace GameOver.Identity.Application.Accounts.Passwords;

internal static class CommonPasswords
{
    private const string ResourceName = "GameOver.Identity.Application.Accounts.Passwords.common-passwords.txt";
    private const char CommentPrefix = '#';

    private static readonly FrozenSet<string> _entries = Load();

    public static bool Contains(string password) => _entries.Contains(password);

    private static FrozenSet<string> Load()
    {
        using var stream = typeof(CommonPasswords).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{ResourceName}' is missing.");
        using var reader = new StreamReader(stream);
        return ReadEntries(reader).ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> ReadEntries(TextReader reader)
    {
        while (reader.ReadLine() is { } line)
        {
            if (!line.StartsWith(CommentPrefix))
                yield return line;
        }
    }
}
