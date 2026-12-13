namespace GameOver.Identity.Domain.Parents;

public static class ParentLogin
{
    public const int MaxLength = 200;

    public static string? Normalize(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return null;

        return trimmed.Length > MaxLength ? trimmed[..MaxLength] : trimmed;
    }
}
