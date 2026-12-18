namespace GameOver.Shared.Policy.Days;

/// <param name="Date">Local date in the family time zone.</param>
/// <param name="Start">First instant of the day, in UTC.</param>
/// <param name="End">First instant of the next day, in UTC.</param>
public sealed record FamilyDay(DateOnly Date, DateTimeOffset Start, DateTimeOffset End);
