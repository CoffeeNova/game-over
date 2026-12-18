namespace GameOver.Shared.Policy.Limits;

/// <param name="AllowedNow">Whether the child may use the evaluated PC now.</param>
/// <param name="SecondsLeft">Seconds left today on the evaluated PC; <c>null</c> means unlimited.</param>
/// <param name="LocalDate">The family-local date of the evaluated instant.</param>
/// <param name="NextDayStart">First instant of the next family day, in UTC.</param>
public sealed record DailyLimitEvaluation(
    bool AllowedNow,
    long? SecondsLeft,
    DateOnly LocalDate,
    DateTimeOffset NextDayStart
);
