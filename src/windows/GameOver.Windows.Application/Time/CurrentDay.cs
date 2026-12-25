using GameOver.Shared.Policy.Days;

namespace GameOver.Windows.Application.Time;

// No family time zone is known yet. Nothing may be blocked because of it.
internal sealed record DayUnknown;

internal union CurrentDay(FamilyDay, DayUnknown);
