using System.Buffers;
using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.Devices.Domain.Pairing;

public readonly record struct UserCode
{
    private static readonly SearchValues<char> _allowedCharacters = SearchValues.Create(Alphabet);
    private readonly string? _value;

    public const string Alphabet = "BCDFGHJKLMNPQRSTVWXZ";
    public const int Length = 8;
    private const int DisplayGroupLength = Length / 2;

    private UserCode(string value)
    {
        _value = value;
    }

    /// <summary>The canonical code, without separators.</summary>
    /// <exception cref="InvalidOperationException">The code is uninitialized.</exception>
    public string Value => _value ?? throw new InvalidOperationException("The user code is uninitialized.");

    /// <summary>The code formatted as two groups separated by a hyphen.</summary>
    public string Display => string.Concat(Value.AsSpan(0, DisplayGroupLength), "-", Value.AsSpan(DisplayGroupLength));

    /// <summary>Builds a code from canonical uppercase characters, without normalization.</summary>
    /// <exception cref="ArgumentException">The characters do not form a canonical code.</exception>
    public static UserCode From(ReadOnlySpan<char> characters)
    {
        if (characters.Length != Length || characters.ContainsAnyExcept(_allowedCharacters))
            throw new ArgumentException(InvalidCodeMessage(), nameof(characters));

        return new UserCode(new string(characters));
    }

    /// <summary>Reads ASCII letters case-insensitively and ignores ASCII spaces and hyphens.</summary>
    public static UserCodeParseResult Parse(string? text)
    {
        Span<char> characters = stackalloc char[Length];
        var count = 0;
        foreach (var character in text.AsSpan())
        {
            if (character is ' ' or '-')
                continue;

            var upper = char.IsAsciiLetterLower(character) ? char.ToUpperInvariant(character) : character;
            if (count == Length || !_allowedCharacters.Contains(upper))
                return InvalidCode();

            characters[count++] = upper;
        }

        return count == Length ? new UserCode(new string(characters)) : InvalidCode();
    }

    public override string ToString() => nameof(UserCode);

    private static ValidationError InvalidCode() => new([InvalidCodeMessage()]);

    private static string InvalidCodeMessage() =>
        $"The user code must contain {Length} letters from the pairing alphabet.";
}

public union UserCodeParseResult(UserCode, ValidationError);
