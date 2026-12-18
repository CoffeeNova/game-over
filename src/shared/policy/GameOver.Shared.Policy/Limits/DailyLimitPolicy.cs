namespace GameOver.Shared.Policy.Limits;

/// <param name="Device">Limits of the evaluated PC.</param>
/// <param name="Shared">Limits on the child's time across all PCs.</param>
public sealed record DailyLimitPolicy(DailyLimits Device, DailyLimits Shared);
