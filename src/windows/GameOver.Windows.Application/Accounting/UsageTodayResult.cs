using GameOver.Shared.Policy.Days;
using GameOver.Windows.Application.Time;

namespace GameOver.Windows.Application.Accounting;

internal sealed record DayUsage(FamilyDay Day, TimeSpan Counted, bool IsVerified);

internal union UsageTodayResult(DayUsage, DayUnknown);
