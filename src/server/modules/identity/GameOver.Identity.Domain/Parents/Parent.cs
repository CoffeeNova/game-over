using GameOver.BuildingBlocks.Domain;

namespace GameOver.Identity.Domain.Parents;

// A parent account bound to one identity provider account (issuer and subject). See ADR-0024 for the email and
// login copies.
public sealed class Parent : AggregateRoot
{
    private Parent() { }

    public string Issuer { get; private set; } = string.Empty;

    public string Subject { get; private set; } = string.Empty;

    public string? Email { get; private set; }

    public string? Login { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Parent Create(
        string issuer,
        string subject,
        string? verifiedEmail,
        string? login,
        DateTimeOffset now
    ) =>
        new()
        {
            Issuer = issuer,
            Subject = subject,
            Email = verifiedEmail,
            Login = ParentLogin.Normalize(login),
            CreatedAt = now,
        };

    public bool UpdateLogin(string? login)
    {
        var normalized = ParentLogin.Normalize(login);
        if (normalized is null || string.Equals(normalized, Login, StringComparison.Ordinal))
            return false;

        Login = normalized;
        return true;
    }

    public bool UpdateEmail(string? verifiedEmail)
    {
        if (verifiedEmail is null || string.Equals(verifiedEmail, Email, StringComparison.Ordinal))
            return false;

        Email = verifiedEmail;
        return true;
    }

    public override string ToString() => $"{nameof(Parent)} {Id}";
}
