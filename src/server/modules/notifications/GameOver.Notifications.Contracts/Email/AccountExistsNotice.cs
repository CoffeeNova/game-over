using GameOver.BuildingBlocks.Contracts.Localization;

namespace GameOver.Notifications.Contracts.Email;

public sealed record AccountExistsNotice(string To, Locale Locale)
{
    public override string ToString() => nameof(AccountExistsNotice);
}
