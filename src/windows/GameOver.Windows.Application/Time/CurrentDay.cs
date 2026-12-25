using GameOver.Shared.Policy.Days;

namespace GameOver.Windows.Application.Time;

internal sealed record DayUnknown;

internal union CurrentDay(FamilyDay, DayUnknown);
