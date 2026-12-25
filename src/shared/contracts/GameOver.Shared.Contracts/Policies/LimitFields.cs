namespace GameOver.Shared.Contracts.Policies;

// Mirrors the range of the policy engine's DailyLimits; shared contracts cannot reference it.
public static class LimitFields
{
    public const int MinMinutes = 0;

    public const int MaxMinutes = 1440;
}
