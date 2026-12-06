namespace GameOver.Identity.Application.Accounts.Passwords;

public static class PasswordErrorCodes
{
    public const string TooShort = "PasswordTooShort";
    public const string TooLong = "PasswordTooLong";
    public const string NeedsLetterAndDigit = "PasswordNeedsLetterAndDigit";
    public const string EqualsEmail = "PasswordEqualsEmail";
    public const string TooCommon = "PasswordTooCommon";
}
