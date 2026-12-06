using System.Text;

namespace GameOver.Identity.Application.Accounts.Passwords;

public static class PasswordPolicy
{
    public const int MinLength = 8;
    public const int MaxLength = 128;
    public const int CompositionFreeLength = 15;

    public static IReadOnlyList<string> Check(string password, string normalizedEmail)
    {
        var shape = Measure(password);
        (bool IsBroken, string Code)[] rules =
        [
            (shape.Length < MinLength, PasswordErrorCodes.TooShort),
            (shape.Length > MaxLength, PasswordErrorCodes.TooLong),
            (shape.LacksRequiredCharacters, PasswordErrorCodes.NeedsLetterAndDigit),
            (EqualsEmail(password, normalizedEmail), PasswordErrorCodes.EqualsEmail),
            (CommonPasswords.Contains(password), PasswordErrorCodes.TooCommon),
        ];
        return [.. rules.Where(rule => rule.IsBroken).Select(rule => rule.Code)];
    }

    // Counts Unicode scalar values, not UTF-16 units, so one emoji is one character.
    private static PasswordShape Measure(string password)
    {
        var shape = new PasswordShape(0, false, false);
        foreach (var rune in password.EnumerateRunes())
        {
            shape = new PasswordShape(
                shape.Length + 1,
                shape.HasLetter || Rune.IsLetter(rune),
                shape.HasDigit || Rune.IsDigit(rune)
            );
        }

        return shape;
    }

    private static bool EqualsEmail(string password, string normalizedEmail) =>
        string.Equals(password.Trim(), normalizedEmail, StringComparison.OrdinalIgnoreCase);

    private readonly record struct PasswordShape(int Length, bool HasLetter, bool HasDigit)
    {
        public bool LacksRequiredCharacters => Length < CompositionFreeLength && !(HasLetter && HasDigit);
    }
}
