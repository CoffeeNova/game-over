using GameOver.BuildingBlocks.Domain;

namespace GameOver.Identity.Domain.Verification;

public sealed record AccountExistsNoticeRequested(string Email, string Locale) : IDomainEvent
{
    // The email address must not reach logs.
    public override string ToString() => nameof(AccountExistsNoticeRequested);
}
