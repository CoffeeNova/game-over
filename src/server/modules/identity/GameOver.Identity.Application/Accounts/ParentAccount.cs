namespace GameOver.Identity.Application.Accounts;

// Email is the normalized address.
public sealed record ParentAccount(Guid Id, string Email, bool EmailConfirmed, string? Locale)
{
    // The generated ToString would print the email.
    public override string ToString() => $"{nameof(ParentAccount)} {Id}";
}
