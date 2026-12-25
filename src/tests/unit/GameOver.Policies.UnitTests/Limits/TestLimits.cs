using GameOver.Shared.Policy.Limits;

namespace GameOver.Policies.UnitTests.Limits;

internal static class TestLimits
{
    public static DailyLimits EveryDay(int minutes) =>
        DailyLimits.Create(minutes, minutes, minutes, minutes, minutes, minutes, minutes);
}
