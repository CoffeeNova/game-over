namespace GameOver.Shared.Policy.Limits;

// Seven fields instead of a collection, so record equality compares the values.
public sealed record DailyLimits
{
    private readonly int? _monday;
    private readonly int? _tuesday;
    private readonly int? _wednesday;
    private readonly int? _thursday;
    private readonly int? _friday;
    private readonly int? _saturday;
    private readonly int? _sunday;

    public const int MaxMinutes = (int)TimeSpan.MinutesPerDay;

    private DailyLimits(
        int? monday,
        int? tuesday,
        int? wednesday,
        int? thursday,
        int? friday,
        int? saturday,
        int? sunday
    )
    {
        _monday = monday;
        _tuesday = tuesday;
        _wednesday = wednesday;
        _thursday = thursday;
        _friday = friday;
        _saturday = saturday;
        _sunday = sunday;
    }

    public static DailyLimits Unlimited { get; } = new(null, null, null, null, null, null, null);

    /// <summary>Creates limits in minutes per weekday; <c>null</c> means unlimited.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A limit is outside 0 to <see cref="MaxMinutes" />.</exception>
    public static DailyLimits Create(
        int? monday,
        int? tuesday,
        int? wednesday,
        int? thursday,
        int? friday,
        int? saturday,
        int? sunday
    ) =>
        new(
            Checked(monday, nameof(monday)),
            Checked(tuesday, nameof(tuesday)),
            Checked(wednesday, nameof(wednesday)),
            Checked(thursday, nameof(thursday)),
            Checked(friday, nameof(friday)),
            Checked(saturday, nameof(saturday)),
            Checked(sunday, nameof(sunday))
        );

    /// <summary>Returns the limit in minutes for the weekday; <c>null</c> means unlimited.</summary>
    public int? For(DayOfWeek day) =>
        day switch
        {
            DayOfWeek.Monday => _monday,
            DayOfWeek.Tuesday => _tuesday,
            DayOfWeek.Wednesday => _wednesday,
            DayOfWeek.Thursday => _thursday,
            DayOfWeek.Friday => _friday,
            DayOfWeek.Saturday => _saturday,
            DayOfWeek.Sunday => _sunday,
            _ => throw new ArgumentOutOfRangeException(nameof(day), day, "Not a day of the week."),
        };

    private static int? Checked(int? minutes, string paramName) =>
        minutes is < 0 or > MaxMinutes
            ? throw new ArgumentOutOfRangeException(paramName, minutes, $"A daily limit is 0 to {MaxMinutes} minutes.")
            : minutes;
}
