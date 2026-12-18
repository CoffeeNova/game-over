namespace GameOver.Shared.Policy.Limits;

// Usage and Grants hold only the family day that FamilyCalendar.Day returns for Now; the engine does not filter by date.
public sealed record DailyLimitInput
{
    public required DailyLimitPolicy Policy { get; init; }

    /// <summary>The evaluated PC. Missing from <see cref="Usage" /> means it was not used.</summary>
    public required Guid DeviceId { get; init; }

    /// <summary>Usage per PC of the child, at most one entry per PC.</summary>
    public required IReadOnlyList<DeviceUsage> Usage { get; init; }

    public required IReadOnlyList<GrantedTime> Grants { get; init; }

    public required DateTimeOffset Now { get; init; }

    /// <summary>IANA time zone ID of the family.</summary>
    public required string TimeZoneId { get; init; }
}
