using GameOver.BuildingBlocks.Domain;

namespace GameOver.Identity.Domain.Verification;

public sealed record VerificationEmailRequested(string Email, string Locale, string Token) : IDomainEvent
{
    // The email address and the token must not reach logs.
    public override string ToString() => nameof(VerificationEmailRequested);
}
