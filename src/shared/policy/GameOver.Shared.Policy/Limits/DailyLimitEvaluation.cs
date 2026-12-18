namespace GameOver.Shared.Policy.Limits;

// SecondsLeft: seconds left today on the evaluated PC, null means unlimited. NextDayStart: first instant of the next family day, in UTC.
public sealed record DailyLimitEvaluation(
    bool AllowedNow,
    long? SecondsLeft,
    DateOnly LocalDate,
    DateTimeOffset NextDayStart
);
