using System.Buffers;
using System.Text;
using GameOver.Devices.Domain.Text;

namespace GameOver.Devices.Domain.Accounts;

// A name is cleaned, never refused: a refused name would stop the report of the whole PC.
public static class AccountName
{
    public const int MaxLength = 256;

    /// <summary>The readable part of a name, at most <see cref="MaxLength"/> characters; null when nothing is left.</summary>
    public static string? Clean(string? name)
    {
        if (name is null)
            return null;

        var cleaned = Cut(RemoveInvisible(name).Trim()).TrimEnd();
        return cleaned.Length == 0 ? null : cleaned;
    }

    private static string RemoveInvisible(string name)
    {
        var kept = new StringBuilder(name.Length);
        var remaining = name.AsSpan();
        while (!remaining.IsEmpty)
        {
            var status = Rune.DecodeFromUtf16(remaining, out var rune, out var consumed);
            if (status is OperationStatus.Done && !InvisibleNameCharacters.Contains(rune))
                kept.Append(remaining[..consumed]);

            remaining = remaining[consumed..];
        }

        return kept.ToString();
    }

    private static string Cut(string name)
    {
        if (name.Length <= MaxLength)
            return name;

        var length = char.IsHighSurrogate(name[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
        return name[..length];
    }
}
