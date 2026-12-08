using System.ComponentModel.DataAnnotations;

namespace GameOver.Shared.Contracts.Identity.Registration;

public sealed record RegisterParentRequest(
    [property: Required, EmailAddress, MaxLength(254)] string Email,
    [property: Required, MaxLength(1024)] string Password,
    [property: MaxLength(35)] string? Locale = null
)
{
    // The generated ToString would print the email and the password.
    public override string ToString() => nameof(RegisterParentRequest);
}
