using GameOver.BuildingBlocks.Contracts.Localization;

namespace GameOver.Notifications.Contracts.Email;

public sealed record VerificationEmail(string To, Locale Locale, Uri Link)
{
    public override string ToString() => nameof(VerificationEmail);
}
