namespace GameOver.Shared.Policy.Days;

/// <param name="Date">Local date in the family time zone.</param>
/// <param name="Start">First instant of the day, in UTC.</param>
/// <param name="End">First instant of the next day, in UTC.</param>
public sealed record FamilyDay(DateOnly Date, DateTimeOffset Start, DateTimeOffset End)
{
    /// <summary>The part of an interval that lies inside this day.</summary>
    public TimeSpan Overlap(DateTimeOffset start, TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero);
        var end = start + duration;
        var from = start > Start ? start : Start;
        var to = end < End ? end : End;
        return to > from ? to - from : TimeSpan.Zero;
    }
}
